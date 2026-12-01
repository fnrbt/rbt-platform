/// X11 window implementing IWindow via pure wire protocol over io_uring
module Rbt.Platform.X11Window

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop
open Rbt.EventLoop.EventLoop
open Rbt.Platform.X11Client
open Rbt.Renderer

#nowarn "9"

// ============================================================================
// Libc helpers for SHM
// ============================================================================

module private Libc =
    [<DllImport("libc", SetLastError = true, EntryPoint = "syscall")>]
    extern int memfd_create_syscall(nativeint nr, nativeint name, uint32 flags)

    [<DllImport("libc", SetLastError = true)>]
    extern int ftruncate(int fd, int64 length)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint mmap(nativeint addr, unativeint length, int prot, int flags, int fd, int64 offset)

    [<DllImport("libc", SetLastError = true)>]
    extern int munmap(nativeint addr, unativeint length)

    [<DllImport("libc", SetLastError = true)>]
    extern int close(int fd)

    [<DllImport("libc", SetLastError = true)>]
    extern int dup(int fd)

    let SYS_MEMFD_CREATE = 319n
    let PROT_READ = 0x1
    let PROT_WRITE = 0x2
    let MAP_SHARED = 0x01

    let memfd_create (name: string) =
        let nameBytes = System.Text.Encoding.UTF8.GetBytes(name + "\x00")
        let namePin = GCHandle.Alloc(nameBytes, GCHandleType.Pinned)
        try
            memfd_create_syscall(SYS_MEMFD_CREATE, namePin.AddrOfPinnedObject(), 0u)
        finally
            namePin.Free()

// ============================================================================
// X11 request encoding — all functions encode at buf[off..] and return length
// ============================================================================

module X11Req =
    let createWindow (buf: byte[]) (off: int) (wid: uint32) (parent: uint32) (x: int16) (y: int16)
                     (w: uint16) (h: uint16) (visual: uint32) (eventMask: uint32) (bgPixel: uint32) : int =
        let valueMask = 2u ||| 2048u  // CW_BACK_PIXEL | CW_EVENT_MASK
        let totalLen = 40
        buf.[off] <- X11.CreateWindow
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU32 buf (off+4) wid
        X11.writeU32 buf (off+8) parent
        X11.writeI16 buf (off+12) x
        X11.writeI16 buf (off+14) y
        X11.writeU16 buf (off+16) w
        X11.writeU16 buf (off+18) h
        X11.writeU16 buf (off+20) 0us   // border_width
        X11.writeU16 buf (off+22) 1us   // class = InputOutput
        X11.writeU32 buf (off+24) visual
        X11.writeU32 buf (off+28) valueMask
        X11.writeU32 buf (off+32) bgPixel
        X11.writeU32 buf (off+36) eventMask
        totalLen

    let mapWindow (buf: byte[]) (off: int) (wid: uint32) : int =
        buf.[off] <- X11.MapWindow
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 2us
        X11.writeU32 buf (off+4) wid
        8

    let createGC (buf: byte[]) (off: int) (gcid: uint32) (drawable: uint32) : int =
        buf.[off] <- X11.CreateGC
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 4us
        X11.writeU32 buf (off+4) gcid
        X11.writeU32 buf (off+8) drawable
        X11.writeU32 buf (off+12) 0u
        16

    let internAtom (buf: byte[]) (off: int) (onlyIfExists: bool) (name: string) : int =
        let nameBytes = System.Text.Encoding.UTF8.GetBytes(name)
        let nameLen = nameBytes.Length
        let padded = X11.pad4 nameLen
        let totalLen = 8 + padded
        buf.[off] <- X11.InternAtom
        buf.[off+1] <- if onlyIfExists then 1uy else 0uy
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU16 buf (off+4) (uint16 nameLen)
        X11.writeU16 buf (off+6) 0us
        Array.Copy(nameBytes, 0, buf, off+8, nameLen)
        for i in nameLen .. padded - 1 do
            buf.[off+8+i] <- 0uy
        totalLen

    let changeProperty (buf: byte[]) (off: int) (window: uint32) (property: uint32) (typ: uint32)
                       (format: byte) (data: byte[]) : int =
        let dataLen = data.Length
        let dataPadded = X11.pad4 dataLen
        let totalLen = 24 + dataPadded
        let numElements =
            match format with
            | 8uy -> dataLen
            | 16uy -> dataLen / 2
            | 32uy -> dataLen / 4
            | _ -> dataLen
        buf.[off] <- X11.ChangeProperty
        buf.[off+1] <- 0uy  // mode = Replace
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU32 buf (off+4) window
        X11.writeU32 buf (off+8) property
        X11.writeU32 buf (off+12) typ
        buf.[off+16] <- format
        buf.[off+17] <- 0uy; buf.[off+18] <- 0uy; buf.[off+19] <- 0uy
        X11.writeU32 buf (off+20) (uint32 numElements)
        Array.Copy(data, 0, buf, off+24, dataLen)
        for i in dataLen .. dataPadded - 1 do
            buf.[off+24+i] <- 0uy
        totalLen

    let queryPointer (buf: byte[]) (off: int) (window: uint32) : int =
        buf.[off] <- X11.QueryPointer
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 2us
        X11.writeU32 buf (off+4) window
        8

    let queryExtension (buf: byte[]) (off: int) (name: string) : int =
        let nameBytes = System.Text.Encoding.UTF8.GetBytes(name)
        let nameLen = nameBytes.Length
        let padded = X11.pad4 nameLen
        let totalLen = 8 + padded
        buf.[off] <- X11.QueryExtension
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU16 buf (off+4) (uint16 nameLen)
        X11.writeU16 buf (off+6) 0us
        Array.Copy(nameBytes, 0, buf, off+8, nameLen)
        for i in nameLen .. padded - 1 do
            buf.[off+8+i] <- 0uy
        totalLen

    let shmQueryVersion (buf: byte[]) (off: int) (majorOpcode: byte) : int =
        buf.[off] <- majorOpcode
        buf.[off+1] <- X11.ShmQueryVersion
        X11.writeU16 buf (off+2) 1us
        4

    let shmAttachFd (buf: byte[]) (off: int) (majorOpcode: byte) (shmseg: uint32) (readOnly: bool) : int =
        buf.[off] <- majorOpcode
        buf.[off+1] <- X11.ShmAttachFd
        X11.writeU16 buf (off+2) 3us   // 12 bytes = 3 words (fd passed via SCM_RIGHTS, not in body)
        X11.writeU32 buf (off+4) shmseg
        buf.[off+8] <- if readOnly then 1uy else 0uy
        buf.[off+9] <- 0uy; buf.[off+10] <- 0uy; buf.[off+11] <- 0uy
        12

    let shmPutImage (buf: byte[]) (off: int) (majorOpcode: byte) (drawable: uint32) (gc: uint32)
                    (totalW: uint16) (totalH: uint16) (srcX: uint16) (srcY: uint16)
                    (srcW: uint16) (srcH: uint16) (dstX: int16) (dstY: int16)
                    (depth: byte) (format: byte) (sendEvent: byte) (shmseg: uint32) (shmOff: uint32) : int =
        buf.[off] <- majorOpcode
        buf.[off+1] <- X11.ShmPutImage
        X11.writeU16 buf (off+2) 10us
        X11.writeU32 buf (off+4) drawable
        X11.writeU32 buf (off+8) gc
        X11.writeU16 buf (off+12) totalW
        X11.writeU16 buf (off+14) totalH
        X11.writeU16 buf (off+16) srcX
        X11.writeU16 buf (off+18) srcY
        X11.writeU16 buf (off+20) srcW
        X11.writeU16 buf (off+22) srcH
        X11.writeI16 buf (off+24) dstX
        X11.writeI16 buf (off+26) dstY
        buf.[off+28] <- depth
        buf.[off+29] <- format
        buf.[off+30] <- sendEvent
        buf.[off+31] <- 0uy
        X11.writeU32 buf (off+32) shmseg
        X11.writeU32 buf (off+36) shmOff
        40

    let shmDetach (buf: byte[]) (off: int) (majorOpcode: byte) (shmseg: uint32) : int =
        buf.[off] <- majorOpcode
        buf.[off+1] <- X11.ShmDetach
        X11.writeU16 buf (off+2) 2us
        X11.writeU32 buf (off+4) shmseg
        8

    let getProperty (buf: byte[]) (off: int) (delete: bool) (window: uint32) (property: uint32)
                    (typ: uint32) (longOffset: uint32) (longLength: uint32) : int =
        buf.[off] <- 20uy  // GetProperty opcode
        buf.[off+1] <- if delete then 1uy else 0uy
        X11.writeU16 buf (off+2) 6us  // 24 bytes = 6 words
        X11.writeU32 buf (off+4) window
        X11.writeU32 buf (off+8) property
        X11.writeU32 buf (off+12) typ
        X11.writeU32 buf (off+16) longOffset
        X11.writeU32 buf (off+20) longLength
        24

    let getSelectionOwner (buf: byte[]) (off: int) (selection: uint32) : int =
        buf.[off] <- 23uy  // GetSelectionOwner opcode
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 2us  // 8 bytes = 2 words
        X11.writeU32 buf (off+4) selection
        8

    let setSelectionOwner (buf: byte[]) (off: int) (owner: uint32) (selection: uint32) (time: uint32) : int =
        buf.[off] <- 22uy  // SetSelectionOwner opcode
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 4us  // 16 bytes = 4 words
        X11.writeU32 buf (off+4) owner
        X11.writeU32 buf (off+8) selection
        X11.writeU32 buf (off+12) time
        16

    let sendEvent (buf: byte[]) (off: int) (propagate: bool) (destination: uint32)
                  (eventMask: uint32) (event: byte[]) : int =
        buf.[off] <- 25uy  // SendEvent opcode
        buf.[off+1] <- if propagate then 1uy else 0uy
        X11.writeU16 buf (off+2) 11us  // 44 bytes = 11 words
        X11.writeU32 buf (off+4) destination
        X11.writeU32 buf (off+8) eventMask
        Array.Copy(event, 0, buf, off+12, 32)
        44
    let openFont (buf: byte[]) (off: int) (fid: uint32) (name: string) : int =
        let nameBytes = System.Text.Encoding.UTF8.GetBytes(name)
        let nameLen = nameBytes.Length
        let padded = X11.pad4 nameLen
        let totalLen = 12 + padded
        buf.[off] <- 45uy  // OpenFont opcode
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU32 buf (off+4) fid
        X11.writeU16 buf (off+8) (uint16 nameLen)
        X11.writeU16 buf (off+10) 0us
        Array.Copy(nameBytes, 0, buf, off+12, nameLen)
        for i in nameLen .. padded - 1 do buf.[off+12+i] <- 0uy
        totalLen

    let createGlyphCursor (buf: byte[]) (off: int) (cid: uint32) (sourceFont: uint32)
                          (maskFont: uint32) (sourceChar: uint16) (maskChar: uint16) : int =
        buf.[off] <- 94uy  // CreateGlyphCursor opcode
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) 8us  // 32 bytes = 8 words
        X11.writeU32 buf (off+4) cid
        X11.writeU32 buf (off+8) sourceFont
        X11.writeU32 buf (off+12) maskFont
        X11.writeU16 buf (off+16) sourceChar
        X11.writeU16 buf (off+18) maskChar
        // foreground RGB (black)
        X11.writeU16 buf (off+20) 0us
        X11.writeU16 buf (off+22) 0us
        X11.writeU16 buf (off+24) 0us
        // background RGB (white)
        X11.writeU16 buf (off+26) 0xFFFFus
        X11.writeU16 buf (off+28) 0xFFFFus
        X11.writeU16 buf (off+30) 0xFFFFus
        32

    let changeWindowAttributes (buf: byte[]) (off: int) (window: uint32) (valueMask: uint32) (values: uint32[]) : int =
        let totalLen = 12 + values.Length * 4
        buf.[off] <- 2uy  // ChangeWindowAttributes opcode
        buf.[off+1] <- 0uy
        X11.writeU16 buf (off+2) (uint16 (totalLen / 4))
        X11.writeU32 buf (off+4) window
        X11.writeU32 buf (off+8) valueMask
        for i in 0 .. values.Length - 1 do
            X11.writeU32 buf (off+12 + i * 4) values.[i]
        totalLen

// ============================================================================
// SHM buffer for X11
// ============================================================================

type private X11ShmBuffer = {
    Fd: int
    Ptr: nativeint
    Size: int
    ShmSeg: uint32
}

// ============================================================================
// X11 Window
// ============================================================================

type X11Window(title: string, initialWidth: int, initialHeight: int) =
    let loop = new IoUringEventLoop(256u)
    let client = new X11Client(loop)

    let mutable windowId = 0u
    let mutable gcId = 0u
    let mutable width = initialWidth
    let mutable height = initialHeight
    let mutable running = false
    let mutable needsRedraw = false
    let wakeFd = WindowNative.createWakeFd()
    let mutable nextTimeoutId = 1
    let timeoutSources = System.Collections.Generic.Dictionary<int, EventSource>()

    let mutable lastMouseX = -1s
    let mutable lastMouseY = -1s
    let mutable motionPending = false

    let mutable wmDeleteWindow = 0u
    let mutable wmProtocols = 0u

    let mutable onInput: (InputEvent -> unit) option = None
    let mutable onRender: (int -> int -> Cmd list) option = None

    let rasterBackend = Raster.create()

    let mutable shmAvailable = false
    let mutable shmMajorOpcode = 0uy
    let mutable shmBuffers: X11ShmBuffer[] = [||]
    let mutable shmBufIdx = 0
    let mutable shmWidth = 0
    let mutable shmHeight = 0

    // Cursor state
    let mutable cursorFontId = 0u
    let cursorCache = System.Collections.Generic.Dictionary<string, uint32>()
    let mutable currentCursor = ""

    let emitInput ev =
        match onInput with Some f -> f ev | None -> ()

    member private _.CreateShmBuffer(w: int, h: int) : X11ShmBuffer =
        let size = w * h * 4
        let fd = Libc.memfd_create "x11-shm"
        if fd < 0 then failwithf "memfd_create failed: errno %d" (Marshal.GetLastWin32Error())
        let ret = Libc.ftruncate(fd, int64 size)
        if ret < 0 then failwithf "ftruncate failed: errno %d" (Marshal.GetLastWin32Error())
        let ptr = Libc.mmap(0n, unativeint size, Libc.PROT_READ ||| Libc.PROT_WRITE, Libc.MAP_SHARED, fd, 0L)
        if ptr = -1n then failwith "mmap failed for X11 SHM buffer"
        let seg = client.GenerateId()
        let fd2 = Libc.dup(fd)
        let len = X11Req.shmAttachFd client.SendBuf client.SendPos shmMajorOpcode seg false
        client.SendWithFds(len, [fd2])
        { Fd = fd; Ptr = ptr; Size = size; ShmSeg = seg }

    member private _.DestroyShmBuffer(buf: X11ShmBuffer) =
        let len = X11Req.shmDetach client.SendBuf client.SendPos shmMajorOpcode buf.ShmSeg
        client.Send(len)
        Libc.munmap(buf.Ptr, unativeint buf.Size) |> ignore
        Libc.close(buf.Fd) |> ignore

    member private this.EnsureShmBuffers() =
        if shmWidth <> width || shmHeight <> height then
            for buf in shmBuffers do
                this.DestroyShmBuffer(buf)
            shmBuffers <- [| this.CreateShmBuffer(width, height); this.CreateShmBuffer(width, height) |]
            shmWidth <- width
            shmHeight <- height

    member private _.ScheduleRedraw() =
        if not needsRedraw then
            needsRedraw <- true
            WindowNative.wake wakeFd

    member _.WindowId = windowId
    member _.Client = client
    member _.Loop = loop

    /// Optional external ClientMessage handler (for XIM)
    member val OnClientMessage: (byte[] -> int -> bool) option = None with get, set

    member private this.HandleEvent(evType: byte, buf: byte[], offset: int) =
        match evType with
        | t when t = X11.KeyPress ->
            let keycode = int buf.[offset + 1]
            emitInput (KeyDown(keycode, uint32 keycode))
            this.ScheduleRedraw()

        | t when t = X11.KeyRelease ->
            let keycode = int buf.[offset + 1]
            emitInput (KeyUp(keycode, uint32 keycode))
            this.ScheduleRedraw()

        | t when t = X11.ButtonPress ->
            let detail = buf.[offset + 1]
            if detail = 4uy then
                emitInput (MouseScroll(0.0, -1.0))
            elif detail = 5uy then
                emitInput (MouseScroll(0.0, 1.0))
            elif detail >= 6uy && detail <= 7uy then
                () // horizontal scroll buttons — ignore for now
            else
                let btn = int detail - 1
                let ex = X11.readI16 buf (offset + 24)
                let ey = X11.readI16 buf (offset + 26)
                emitInput (MouseButton(btn, true, float ex, float ey))
            this.ScheduleRedraw()

        | t when t = X11.ButtonRelease ->
            let detail = buf.[offset + 1]
            if detail >= 4uy && detail <= 7uy then
                () // scroll buttons handled on press
            else
                let btn = int detail - 1
                let ex = X11.readI16 buf (offset + 24)
                let ey = X11.readI16 buf (offset + 26)
                emitInput (MouseButton(btn, false, float ex, float ey))
            this.ScheduleRedraw()

        | t when t = X11.MotionNotify ->
            lastMouseX <- X11.readI16 buf (offset + 24)
            lastMouseY <- X11.readI16 buf (offset + 26)
            emitInput (MouseMove(float lastMouseX, float lastMouseY))
            motionPending <- true

        | t when t = X11.EnterNotify ->
            lastMouseX <- X11.readI16 buf (offset + 24)
            lastMouseY <- X11.readI16 buf (offset + 26)
            emitInput (MouseMove(float lastMouseX, float lastMouseY))
            motionPending <- true

        | t when t = X11.LeaveNotify ->
            lastMouseX <- -1s
            lastMouseY <- -1s
            motionPending <- false
            emitInput MouseLeave

        | t when t = X11.FocusIn || t = X11.FocusOut ->
            emitInput (FocusChange(t = X11.FocusIn))
            this.ScheduleRedraw()

        | t when t = X11.Expose ->
            this.ScheduleRedraw()

        | t when t = X11.ConfigureNotify ->
            let newW = int (X11.readU16 buf (offset + 20))
            let newH = int (X11.readU16 buf (offset + 22))
            if newW <> width || newH <> height then
                width <- newW
                height <- newH
                emitInput (Resize(width, height))
                this.ScheduleRedraw()

        | t when t = X11.ClientMessage ->
            let handled =
                match this.OnClientMessage with
                | Some handler -> handler buf offset
                | None -> false
            if not handled then
                let data0 = X11.readU32 buf (offset + 12)
                if data0 = wmDeleteWindow then
                    emitInput InputEvent.Close
                    running <- false

        | _ -> ()

    member private this.QueryPointerAsync() =
        let len = X11Req.queryPointer client.SendBuf client.SendPos windowId
        client.SendWithReply(len, fun buf off _len ->
            let winX = X11.readI16 buf (off + 20)
            let winY = X11.readI16 buf (off + 22)
            if winX <> lastMouseX || winY <> lastMouseY then
                lastMouseX <- winX
                lastMouseY <- winY
                emitInput (MouseMove(float winX, float winY))
                this.ScheduleRedraw()
            else
                motionPending <- false)

    member private this.RenderFrame() =
        match onRender with
        | Some render ->
            // Clear before calling render so RequestRedraw() inside the callback works
            needsRedraw <- false
            try
                let sw = System.Diagnostics.Stopwatch.StartNew()
                let cmds = render width height
                let buildMs = sw.Elapsed.TotalMilliseconds

                if shmAvailable then
                    this.EnsureShmBuffers()
                    let buf = shmBuffers.[shmBufIdx]
                    shmBufIdx <- (shmBufIdx + 1) % 2
                    let fb = Framebuffer.fromNative buf.Ptr width height
                    sw.Restart()
                    rasterBackend.InitInto fb
                    rasterBackend.Submit cmds
                    rasterBackend.Finish() |> ignore
                    let rasterMs = sw.Elapsed.TotalMilliseconds
                    let len = X11Req.shmPutImage client.SendBuf client.SendPos shmMajorOpcode windowId gcId
                                (uint16 width) (uint16 height)
                                0us 0us (uint16 width) (uint16 height)
                                0s 0s client.Setup.RootDepth 2uy
                                0uy buf.ShmSeg 0u
                    client.Send(len)
                    eprintfn "[render] %dx%d build=%.1fms raster=%.1fms cmds=%d" width height buildMs rasterMs cmds.Length
                else
                    rasterBackend.Init width height
                    rasterBackend.Submit cmds
                    let _fb = rasterBackend.Finish()
                    eprintfn "[X11] Warning: no SHM, rendering not available"
            with ex ->
                eprintfn "[render] EXCEPTION: %s" (ex.ToString())
        | None -> ()

    /// Map freedesktop cursor name to X11 cursor-font glyph index
    static member private CursorGlyph(name: string) : uint16 =
        match name with
        | "text"    -> 152us  // XC_xterm
        | "pointer" -> 60us   // XC_hand2
        | "grab"    -> 52us   // XC_fleur
        | _         -> 68us   // XC_left_ptr (default)

    member private this.EnsureCursorFont() =
        if cursorFontId = 0u then
            cursorFontId <- client.GenerateId()
            let len = X11Req.openFont client.SendBuf client.SendPos cursorFontId "cursor"
            client.Send(len)

    member private this.SetCursorShape(name: string) =
        if name = currentCursor || windowId = 0u then () else
        currentCursor <- name
        this.EnsureCursorFont()
        let cursorId =
            match cursorCache.TryGetValue(name) with
            | true, id -> id
            | _ ->
                let id = client.GenerateId()
                let glyph = X11Window.CursorGlyph(name)
                let len = X11Req.createGlyphCursor client.SendBuf client.SendPos id cursorFontId cursorFontId glyph (glyph + 1us)
                client.Send(len)
                cursorCache.[name] <- id
                id
        // CW_CURSOR = 0x4000 (bit 14)
        let len = X11Req.changeWindowAttributes client.SendBuf client.SendPos windowId 0x4000u [| cursorId |]
        client.Send(len)
    interface IWindow with
        member this.Run(inputHandler, renderHandler) =
            onInput <- Some inputHandler
            onRender <- Some renderHandler

            client.Connect()
            eprintfn "[backend] X11 direct (no libxcb)"

            client.OnEvent(fun evType buf off -> this.HandleEvent(evType, buf, off))

            // Create window
            windowId <- client.GenerateId()
            let eventMask =
                1u ||| 2u ||| 4u ||| 8u ||| 16u ||| 32u ||| 64u
                ||| 32768u ||| 131072u ||| 2097152u

            let len = X11Req.createWindow client.SendBuf client.SendPos windowId client.Setup.RootWindow
                        0s 0s (uint16 width) (uint16 height)
                        client.Setup.RootVisual eventMask client.Setup.BlackPixel
            client.Send(len)

            // Create GC
            gcId <- client.GenerateId()
            let len = X11Req.createGC client.SendBuf client.SendPos gcId windowId
            client.Send(len)

            // Query MIT-SHM extension
            let len = X11Req.queryExtension client.SendBuf client.SendPos "MIT-SHM"
            client.SendWithReply(len, fun buf off _len ->
                let present = buf.[off + 8]
                if present <> 0uy then
                    shmMajorOpcode <- buf.[off + 9]
                    let len2 = X11Req.shmQueryVersion client.SendBuf client.SendPos shmMajorOpcode
                    client.SendWithReply(len2, fun _buf2 _off2 _len2 ->
                        shmAvailable <- true
                        this.ScheduleRedraw()
                        eprintfn "[backend] X11 SHM extension available (opcode %d)" (int shmMajorOpcode))
                else
                    eprintfn "[backend] X11 SHM extension not available"
                    this.ScheduleRedraw())

            // Intern atoms for WM_PROTOCOLS / WM_DELETE_WINDOW
            let len = X11Req.internAtom client.SendBuf client.SendPos true "WM_PROTOCOLS"
            client.SendWithReply(len, fun buf off _len ->
                wmProtocols <- X11.readU32 buf (off + 8)
                let len2 = X11Req.internAtom client.SendBuf client.SendPos false "WM_DELETE_WINDOW"
                client.SendWithReply(len2, fun buf2 off2 _len2 ->
                    wmDeleteWindow <- X11.readU32 buf2 (off2 + 8)
                    if wmProtocols <> 0u && wmDeleteWindow <> 0u then
                        let data = BitConverter.GetBytes(wmDeleteWindow)
                        let len3 = X11Req.changeProperty client.SendBuf client.SendPos windowId wmProtocols 4u 32uy data
                        client.Send(len3)))

            // Set title
            let titleBytes = System.Text.Encoding.UTF8.GetBytes(title)
            let len = X11Req.changeProperty client.SendBuf client.SendPos windowId 39u 31u 8uy titleBytes
            client.Send(len)

            // Map window
            let len = X11Req.mapWindow client.SendBuf client.SendPos windowId
            client.Send(len)

            // Start async receive loop
            client.SubmitRecv()

            // Register eventfd for wake-up (RequestRedraw writes to this)
            loop.AddFd(wakeFd, PollFlags.In, fun (_fd, _flags, _mem) ->
                WindowNative.drain wakeFd
                if motionPending && lastMouseX >= 0s then
                    this.QueryPointerAsync()
                if needsRedraw then
                    this.RenderFrame()
            ) |> ignore

            // Run event loop — blocks until I/O or wake-up, no polling
            running <- true
            while running do
                loop.Dispatch(1000) |> ignore

            // Cleanup
            for buf in shmBuffers do
                this.DestroyShmBuffer(buf)
            shmBuffers <- [||]

        member this.RequestRedraw() =
            this.ScheduleRedraw()

        member _.SetTimeout(delayMs, callback) =
            let id = nextTimeoutId
            nextTimeoutId <- nextTimeoutId + 1
            let source = loop.AddTimer(delayMs, fun () -> callback(); false)
            timeoutSources.[id] <- source
            id

        member _.ClearTimeout(id) =
            match timeoutSources.TryGetValue(id) with
            | true, source ->
                loop.RemoveSource(source)
                timeoutSources.Remove(id) |> ignore
            | _ -> ()

        member _.Close() =
            running <- false
            loop.Terminate()

        member this.SetCursor(name) =
            this.SetCursorShape(name)

        member _.HasServerDecorations = true
        member _.InteractiveMove() = ()
        member _.SetMinimized() = ()
        member _.ToggleMaximize() = ()
        member _.SetTitle(_) = ()

    static member Create(title, width, height) : IWindow =
        X11Window(title, width, height) :> IWindow
