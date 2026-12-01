/// Wayland window implementing IWindow via xdg-shell + SHM
module Rbt.Platform.WaylandWindow

open System
open System.Runtime.InteropServices
open Rbt.EventLoop.EventLoop
open Rbt.Platform.WlProtocol
open Rbt.Renderer
open Rbt.Platform.WaylandClient
open Rbt.Platform.ShmBuffer

let private cursorShape (name: string) : uint32 =
    match name with
    | "text"    -> uint32 WpCursorShapeDeviceV1Shape.Text
    | "pointer" -> uint32 WpCursorShapeDeviceV1Shape.Pointer
    | "grab"    -> uint32 WpCursorShapeDeviceV1Shape.Grab
    | _         -> uint32 WpCursorShapeDeviceV1Shape.Default


module private KeymapNative =
    [<Literal>]
    let PROT_READ = 0x1
    [<Literal>]
    let MAP_PRIVATE = 0x02
    [<DllImport("libc", SetLastError = true)>]
    extern nativeint mmap(nativeint addr, unativeint length, int prot, int flags, int fd, int64 offset)
    [<DllImport("libc", SetLastError = true)>]
    extern int munmap(nativeint addr, unativeint length)
    [<DllImport("libc", SetLastError = true)>]
    extern int close(int fd)

module private GlBlit =
    [<DllImport("libGLESv2.so.2")>]
    extern void glGetIntegerv(int pname, int& value)
    [<DllImport("libGLESv2.so.2")>]
    extern void glBindFramebuffer(int target, int framebuffer)
    [<DllImport("libGLESv2.so.2")>]
    extern void glBlitFramebuffer(int sx0, int sy0, int sx1, int sy1, int dx0, int dy0, int dx1, int dy1, int mask, int filter)
    let flippedTo target width height =
        let mutable source = 0
        glGetIntegerv(0x8CA6, &source)
        glBindFramebuffer(0x8CA8, source)
        glBindFramebuffer(0x8CA9, target)
        glBlitFramebuffer(0, 0, width, height, 0, height, width, 0, 0x4000, 0x2600)
        glBindFramebuffer(0x8D40, source)

/// Wayland window state
type WaylandWindow(title: string, initialWidth: int, initialHeight: int) =
    let traceInput = System.Environment.GetEnvironmentVariable "WISP_TRACE_INPUT" = "1"
    let loop = new IoUringEventLoop(256u)
    let client = new WaylandClient(loop)

    // Protocol object IDs
    let mutable registryId = 0u
    let mutable registrySyncId = 0u
    let mutable seatVersion = 0u
    let mutable compositorId = 0u
    let mutable shmGlobalId = 0u
    let mutable seatId = 0u
    let mutable xdgWmBaseId = 0u

    let mutable wlSurfaceId = 0u
    let mutable xdgSurfaceId = 0u
    let mutable xdgToplevelId = 0u
    let mutable wlShmPoolId = 0u
    let mutable wlBufferIds = [| 0u; 0u |]
    let mutable wlPointerId = 0u
    let mutable wlKeyboardId = 0u
    let mutable callbackId = 0u
    let mutable textInputManagerId = 0u
    let mutable textInputId = 0u
    let mutable cursorShapeManagerId = 0u
    let mutable cursorShapeDeviceId = 0u
    let mutable decorationManagerId = 0u
    let mutable toplevelDecorationId = 0u

    // Global names from wl_registry
    let mutable compositorGlobalName = 0u
    let mutable shmGlobalName = 0u
    let mutable seatGlobalName = 0u
    let mutable xdgWmBaseGlobalName = 0u
    let mutable textInputManagerGlobalName = 0u
    let mutable cursorShapeManagerGlobalName = 0u
    let mutable decorationManagerGlobalName = 0u

    // Cursor state
    let mutable pointerEnterSerial = 0u
    let mutable currentCursorName = ""
    let mutable lastButtonSerial = 0u


    // Window state
    let mutable width = initialWidth
    let mutable height = initialHeight
    let mutable configured = false
    let mutable windowActivated = true
    let mutable isMaximized = false
    let mutable running = false
    let mutable needsRedraw = true
    let mutable frameCallbackPending = false
    // Frame-callback pacing with a watchdog: the next frame normally waits for wl_callback.done,
    // but a compositor can stop sending callbacks for an unfocused/occluded surface. If a frame
    // has been in flight past the watchdog window, render anyway so the window never freezes.
    let renderClock = System.Diagnostics.Stopwatch.StartNew()
    let mutable lastPresentMs = 0L
    let wakeFd = WindowNative.createWakeFd()
    let mutable nextTimeoutId = 1
    let timeoutSources = System.Collections.Generic.Dictionary<int, EventSource>()
    let timeoutLock = obj ()
    // Repeat starts only after the compositor supplies repeat_info.
    let mutable repeatRateHz = 0
    let mutable repeatDelayMs = 400
    let mutable repeatKey: uint32 option = None
    let mutable repeatTimer: EventSource option = None
    // libxkbcommon translation of the compositor's keymap; correct keysyms for the user's layout.
    let xkb = Xkb.Keyboard()
    let pendingTimeouts = System.Collections.Generic.Dictionary<int, int * (unit -> unit)>()
    let mutable pendingConfigure = false
    let mutable lastConfigureSerial = 0u

    // Mouse state
    let mutable mouseX = 0.0
    let mutable mouseY = 0.0

    // Text input state (batched per Done event)
    let mutable textInputEnabled = false
    let mutable pendingPreeditText: string option = None
    let mutable pendingPreeditCursorBegin = 0
    let mutable pendingPreeditCursorEnd = 0
    let mutable pendingCommitText: string option = None
    let mutable pendingDeleteBefore = 0u
    let mutable pendingDeleteAfter = 0u
    let mutable textInputSerial = 0u

    // SHM pool (created after globals are bound)
    let mutable shmPool: ShmPool option = None

    // ── Zero-copy GL-direct presentation (VIDTERM_GL_DIRECT) ──
    // When active, frames render into GBM dmabufs wrapped as wl_buffers via
    // zwp_linux_dmabuf_v1, skipping glReadPixels + software-raster-into-SHM.
    let mutable linuxDmabufGlobalName = 0u
    let mutable linuxDmabufId = 0u
    let mutable glDirectRequested = false        // Host opted in (accelerated + env flag)
    let mutable glDirectActive = false           // init succeeded; the GL path is live
    let mutable glCtx: GbmDmabuf.GlDirectContext option = None
    let mutable glBufW = 0
    let mutable glBufH = 0
    let mutable glBackend: Rbt.Renderer.GlBackend.PersistentGlBackend option = None
    let mutable glBos: GbmDmabuf.DmabufBo[] = [||]

    // Callbacks
    let mutable onInput: (InputEvent -> unit) option = None
    let mutable onRender: (int -> int -> Rbt.Renderer.Cmd list) option = None

    // Renderer backend
    let rasterBackend = Rbt.Renderer.Raster.create()

    let emitInput ev =
        match onInput with Some f -> f ev | None -> ()

    /// External handler for text events from the compositor.
    /// Callback receives: (eventType: string, text: string, cursor: int)
    /// eventType is "commit", "preedit", or "preedit_end"
    member val OnTextEvent: (string -> string -> int -> unit) option = None with get, set

    /// Enable text input (called when a TextInput widget gains focus)
    member this.EnableTextInput(x: int, y: int, w: int, h: int) =
        if textInputId <> 0u then
            textInputEnabled <- true
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3Enable buf textInputId)
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3SetContentType buf textInputId 0u 0u)
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3SetCursorRectangle buf textInputId x y w h)
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3Commit buf textInputId)

    /// Disable text input (called when TextInput loses focus)
    member this.DisableTextInput() =
        if textInputId <> 0u && textInputEnabled then
            textInputEnabled <- false
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3Disable buf textInputId)
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3Commit buf textInputId)

    /// Update cursor rectangle for IME candidate window positioning
    member this.UpdateCursorRect(x: int, y: int, w: int, h: int) =
        if textInputId <> 0u && textInputEnabled then
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3SetCursorRectangle buf textInputId x y w h)
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputV3Commit buf textInputId)

    /// Send a request using the generated encoder
    member private _.Send(encodeFn: byte[] -> int) =
        client.SendRequest(encodeFn)

    member private _.SendWithFds(encodeFn: byte[] -> int, fds: int list) =
        client.SendRequest(encodeFn, fds)

    /// Handle registry global events
    member private this.HandleRegistryGlobal(name: uint32, iface: string, version: uint32) =
        if traceInput then eprintfn "[wayland] global: %s v%d" iface version
        match iface with
        | "wl_compositor" ->
            compositorGlobalName <- name
            compositorId <- client.AllocId()
            client.RegisterObject(compositorId, "wl_compositor")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "wl_compositor" (min version 6u) compositorId)
        | "wl_shm" ->
            shmGlobalName <- name
            shmGlobalId <- client.AllocId()
            client.RegisterObject(shmGlobalId, "wl_shm")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "wl_shm" (min version 1u) shmGlobalId)
        | "wl_seat" ->
            seatGlobalName <- name
            seatId <- client.AllocId()
            client.RegisterObject(seatId, "wl_seat")
            seatVersion <- min version 7u
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "wl_seat" seatVersion seatId)
        | "xdg_wm_base" ->
            xdgWmBaseGlobalName <- name
            xdgWmBaseId <- client.AllocId()
            client.RegisterObject(xdgWmBaseId, "xdg_wm_base")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "xdg_wm_base" (min version 2u) xdgWmBaseId)
        | "zwp_text_input_manager_v3" ->
            textInputManagerGlobalName <- name
            textInputManagerId <- client.AllocId()
            client.RegisterObject(textInputManagerId, "zwp_text_input_manager_v3")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "zwp_text_input_manager_v3" (min version 1u) textInputManagerId)
        | "zwp_linux_dmabuf_v1" ->
            // Bind at >=2 for create_immed; cap at 3 (v4 replaces format/modifier events
            // with feedback — we don't need either, we use a fixed XRGB8888/LINEAR bo).
            linuxDmabufGlobalName <- name
            linuxDmabufId <- client.AllocId()
            client.RegisterObject(linuxDmabufId, "zwp_linux_dmabuf_v1")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "zwp_linux_dmabuf_v1" (min version 3u) linuxDmabufId)
        | "wp_cursor_shape_manager_v1" ->
            cursorShapeManagerGlobalName <- name
            cursorShapeManagerId <- client.AllocId()
            client.RegisterObject(cursorShapeManagerId, "wp_cursor_shape_manager_v1")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "wp_cursor_shape_manager_v1" (min version 1u) cursorShapeManagerId)
        | "zxdg_decoration_manager_v1" ->
            decorationManagerGlobalName <- name
            decorationManagerId <- client.AllocId()
            client.RegisterObject(decorationManagerId, "zxdg_decoration_manager_v1")
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "zxdg_decoration_manager_v1" (min version 1u) decorationManagerId)
            this.RequestDecoration()
        | _ -> ()

    /// Create surface and xdg shell objects once globals are bound
    member private this.CreateSurface() =
        // Create wl_surface
        wlSurfaceId <- client.AllocId()
        client.RegisterObject(wlSurfaceId, "wl_surface")
        this.Send(fun arr -> let buf = Span arr in encodeWlCompositorCreateSurface buf compositorId wlSurfaceId)

        // Create xdg_surface
        xdgSurfaceId <- client.AllocId()
        client.RegisterObject(xdgSurfaceId, "xdg_surface")
        this.Send(fun arr -> let buf = Span arr in encodeXdgWmBaseGetXdgSurface buf xdgWmBaseId xdgSurfaceId wlSurfaceId)

        // Create xdg_toplevel
        xdgToplevelId <- client.AllocId()
        client.RegisterObject(xdgToplevelId, "xdg_toplevel")
        this.Send(fun arr -> let buf = Span arr in encodeXdgSurfaceGetToplevel buf xdgSurfaceId xdgToplevelId)

        // Set title and app_id
        this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelSetTitle buf xdgToplevelId title)
        let appId =
            if String.IsNullOrWhiteSpace(title) then "widgets"
            else title.Trim().ToLowerInvariant().Replace(" ", "-")
        this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelSetAppId buf xdgToplevelId appId)
        this.RequestDecoration()
        // Commit to trigger configure
        this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceCommit buf wlSurfaceId)

    /// Request server-side decoration once both the toplevel and the decoration manager are ready
    member private this.RequestDecoration() =
        if decorationManagerId <> 0u && xdgToplevelId <> 0u && toplevelDecorationId = 0u then
            toplevelDecorationId <- client.AllocId()
            client.RegisterObject(toplevelDecorationId, "zxdg_toplevel_decoration_v1")
            this.Send(fun arr -> let buf = Span arr in encodeZxdgDecorationManagerV1GetToplevelDecoration buf decorationManagerId toplevelDecorationId xdgToplevelId)
            this.Send(fun arr -> let buf = Span arr in encodeZxdgToplevelDecorationV1SetMode buf toplevelDecorationId (uint32 ZxdgToplevelDecorationV1Mode.ServerSide))

    /// Create SHM pool and buffers
    member private this.CreateShmPool() =
        let pool = new ShmPool(width, height)
        shmPool <- Some pool

        // Create wl_shm_pool
        wlShmPoolId <- client.AllocId()
        client.RegisterObject(wlShmPoolId, "wl_shm_pool")
        this.SendWithFds(
            (fun arr -> let buf = Span arr in encodeWlShmCreatePool buf shmGlobalId wlShmPoolId -1 (*fd placeholder*) pool.PoolSize),
            [pool.Fd])

        // Create two wl_buffer objects from the pool
        for i in 0 .. 1 do
            wlBufferIds.[i] <- client.AllocId()
            client.RegisterObject(wlBufferIds.[i], "wl_buffer")
            this.Send(fun arr ->
                let buf = Span arr
                encodeWlShmPoolCreateBuffer buf wlShmPoolId wlBufferIds.[i]
                    (pool.BufferOffset(i)) width height pool.Stride
                    (uint32 WlShmFormat.Argb8888))

    /// Recreate SHM pool for new size
    member private this.RecreateShmPool() =
        // Dispose old pool
        match shmPool with
        | Some pool ->
            for buffer in wlBufferIds do
                this.Send(fun arr -> encodeWlBufferDestroy (Span arr) buffer)
            this.Send(fun arr -> encodeWlShmPoolDestroy (Span arr) wlShmPoolId)
            pool.Dispose()
        | None -> ()

        this.CreateShmPool()

    /// Host opt-in: request the zero-copy GL-direct path (only honoured with the env flag
    /// set and a working GBM/EGL/dmabuf stack; otherwise the SHM path is used unchanged).
    member this.RequestGlDirect(want: bool) = glDirectRequested <- want

    /// Whether frames are currently presented through the GL-direct (dmabuf) path.
    member _.GlDirectActive = glDirectActive

    /// Allocate N dmabuf render targets at (w,h) and wrap each as a wl_buffer via
    /// zwp_linux_dmabuf_v1.create_immed. Returns false (and cleans up) on any failure.
    member private this.AllocGlBuffers(w: int, h: int) : bool =
        match glCtx with
        | None -> false
        | Some ctx ->
            let bos = System.Collections.Generic.List<GbmDmabuf.DmabufBo>()
            let mutable ok = true
            for _ in 0 .. 1 do
                if ok then
                    match GbmDmabuf.tryAllocBo ctx w h with
                    | Some bo ->
                        // create_params → add(fd) → create_immed(buffer) → destroy(params).
                        let paramsId = client.AllocId()
                        client.RegisterObject(paramsId, "zwp_linux_buffer_params_v1")
                        this.Send(fun arr -> GbmDmabuf.Proto.createParams arr linuxDmabufId paramsId)
                        // fd travels via ancillary data; keep it open for the bo's lifetime
                        // (closing before the SENDMSG SQE runs would race the transfer).
                        this.SendWithFds((fun arr -> GbmDmabuf.Proto.add arr paramsId 0u bo.Offset bo.Stride bo.ModifierHi bo.ModifierLo), [bo.Fd])
                        let bufId = client.AllocId()
                        client.RegisterObject(bufId, "wl_buffer")
                        this.Send(fun arr -> GbmDmabuf.Proto.createImmed arr paramsId bufId w h GbmDmabuf.DRM_FORMAT_XRGB8888 0u)
                        this.Send(fun arr -> GbmDmabuf.Proto.destroyParams arr paramsId)
                        bo.WlBufferId <- bufId
                        bos.Add bo
                    | None -> ok <- false
            if ok && bos.Count = 2 then
                glBos <- bos.ToArray()
                glBufW <- w; glBufH <- h
                true
            else
                for bo in bos do
                    if bo.WlBufferId <> 0u then this.Send(fun arr -> let b = Span arr in encodeWlBufferDestroy b bo.WlBufferId)
                    GbmDmabuf.destroyBo ctx bo
                glBos <- [||]
                false

    member private this.FreeGlBuffers() =
        match glCtx with
        | Some ctx ->
            for bo in glBos do
                if bo.WlBufferId <> 0u then this.Send(fun arr -> let b = Span arr in encodeWlBufferDestroy b bo.WlBufferId)
                GbmDmabuf.destroyBo ctx bo
            glBos <- [||]
        | None -> ()

    /// Attempt to bring up the GL-direct path. Any failure leaves glDirectActive=false and
    /// the caller falls back to SHM. Returns true only when the path is fully live.
    member private this.TryInitGlDirect() : bool =
        if not glDirectRequested then false
        elif System.Environment.GetEnvironmentVariable "VIDTERM_GL_DIRECT" <> "1" then false
        elif linuxDmabufId = 0u then
            eprintfn "[gldirect] zwp_linux_dmabuf_v1 not advertised; using SHM"; false
        else
        match GbmDmabuf.tryInitContext () with
        | None -> false
        | Some ctx ->
            let backend = Rbt.Renderer.GlBackend.createPersistentOn ctx.Egl width height
            glCtx <- Some ctx
            glBackend <- Some backend
            if this.AllocGlBuffers(width, height) then
                glDirectActive <- true
                eprintfn "[gldirect] active: dmabuf %dx%d, wl_buffers created (%d), presenting" width height glBos.Length
                true
            else
                backend.Destroy()
                GbmDmabuf.teardown ctx
                glCtx <- None; glBackend <- None
                eprintfn "[gldirect] buffer allocation failed; using SHM"
                false

    /// Resize the GL-direct render targets to the current window size. On failure, tears
    /// down GL-direct and switches to SHM for the rest of the session.
    member private this.ResizeGlDirect() =
        match glCtx, glBackend with
        | Some ctx, Some oldBackend ->
            this.FreeGlBuffers()
            oldBackend.Destroy()
            let backend = Rbt.Renderer.GlBackend.createPersistentOn ctx.Egl width height
            glBackend <- Some backend
            if not (this.AllocGlBuffers(width, height)) then
                eprintfn "[gldirect] resize realloc failed; falling back to SHM"
                backend.Destroy()
                GbmDmabuf.teardown ctx
                glCtx <- None; glBackend <- None; glDirectActive <- false
                this.CreateShmPool()
        | _ -> ()

    member private this.TeardownGlDirect() =
        if glDirectActive || glCtx.IsSome then
            this.FreeGlBuffers()
            (match glBackend with Some b -> b.Destroy() | None -> ())
            (match glCtx with Some c -> GbmDmabuf.teardown c | None -> ())
            glBackend <- None; glCtx <- None; glDirectActive <- false

    member private this.StopRepeat() =
        repeatKey <- None
        match repeatTimer with
        | Some t -> loop.RemoveSource t; repeatTimer <- None
        | None -> ()

    /// Begin auto-repeat for an evdev key: first after repeatDelayMs, then at repeatRateHz.
    member private this.StartRepeat(key: uint32) =
        this.StopRepeat()
        if repeatRateHz > 0 && xkb.Repeats(key + 8u) then
            repeatKey <- Some key
            let keycode = int key + 8
            let intervalMs = max 1 (1000 / repeatRateHz)
            let rec fire () =
                if repeatKey = Some key then
                    emitInput (KeyDown(keycode, xkb.KeysymOf(uint32 keycode)))
                    this.ScheduleRedraw()
                    true
                else false
            repeatTimer <- Some (loop.AddTimer(repeatDelayMs, fun () ->
                if repeatKey = Some key then
                    // Switch from the initial delay to the repeat interval.
                    repeatTimer <- Some (loop.AddTimer(intervalMs, fire))
                false))

    /// Loop thread only: turn timeouts posted from other threads into loop timers.
    member private _.DrainPostedTimeouts() =
        let posted = lock timeoutLock (fun () ->
            let items = pendingTimeouts |> Seq.map (fun kv -> kv.Key, kv.Value) |> Seq.toArray
            pendingTimeouts.Clear()
            items)
        if traceInput && posted.Length > 0 then eprintfn "[wayland] drained %d posted timeouts" posted.Length
        for (id, (delayMs, callback)) in posted do
            let source = loop.AddTimer(delayMs, fun () ->
                lock timeoutLock (fun () -> timeoutSources.Remove(id) |> ignore)
                callback(); false)
            lock timeoutLock (fun () -> timeoutSources.[id] <- source)

    /// True when a new frame may be presented: no callback pending (fast path), or the in-flight
    /// callback has exceeded the watchdog window (self-heals a compositor that stopped pacing us).
    /// A new frame may be committed only when no frame is in flight. Committing a second buffer
    /// before the callback is what lets both dmabufs become "busy" at once; if the surface is then
    /// occluded (no callback, no buffer release) the window deadlocks. One-commit-per-callback keeps
    /// at most one buffer outstanding, so a free buffer always remains to recover into.
    member private _.PacingReady() = not frameCallbackPending

    member private this.ScheduleRedraw() =
        // Always (re)arm: needsRedraw may already be true from a frame that could not render
        // (both buffers busy) with no frame callback in flight — early-outing there would
        // leave the window stale until some unrelated event arrived.
        if traceInput then eprintfn "[wayland] ScheduleRedraw configured=%b frameCbPending=%b" configured frameCallbackPending
        needsRedraw <- true
        // Nothing in flight: render now. RenderFrame commits and requests the frame callback;
        // a bare wl_surface.frame request without a commit never fires (the callback is
        // double-buffered state), which used to leave the window frozen until an unrelated
        // configure/activation happened to render.
        if configured && this.PacingReady() then this.RenderFrame()
        WindowNative.wake wakeFd

    /// Render a frame
    member private this.RenderFrame() =
        if traceInput then eprintfn "[wayland] RenderFrame configured=%b glDirect=%b" configured glDirectActive
        if not configured then () else
        if glDirectActive then this.RenderFrameGlDirect() else

        match shmPool, onRender with
        | Some pool, Some render ->
            needsRedraw <- false  // Clear before render so RequestRedraw() in callback works
            match pool.GetBuffer() with
            | Some slot ->
                let _sw = if traceInput then System.Diagnostics.Stopwatch.StartNew() else null
                // Get Cmd list from app
                let cmds = render width height
                let _tRender = if traceInput then _sw.Elapsed.TotalMilliseconds else 0.0

                // Render directly into SHM (zero-copy)
                let fb = Framebuffer.fromNative slot.Ptr width height
                rasterBackend.InitInto fb
                rasterBackend.Submit cmds
                rasterBackend.Finish() |> ignore
                slot.InUse <- true
                if traceInput then eprintfn "[perf] frame: app+gl=%.1fms shm=%.1fms total=%.1fms" _tRender (_sw.Elapsed.TotalMilliseconds - _tRender) _sw.Elapsed.TotalMilliseconds

                // Determine which wl_buffer to attach
                let slotIdx = pool.SlotIndex(slot)
                let bufferWlId = wlBufferIds.[slotIdx]

                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceAttach buf wlSurfaceId bufferWlId 0 0)
                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceDamage buf wlSurfaceId 0 0 (int32 width) (int32 height))
                // The frame request is double-buffered surface state: it must be sent BEFORE the
                // commit that carries it, or it only fires after the *next* commit (never, if
                // that commit is waiting on this callback).
                this.RequestFrameCallback()
                frameCallbackPending <- true
                lastPresentMs <- renderClock.ElapsedMilliseconds
                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceCommit buf wlSurfaceId)

            | None ->
                // Both buffers in use, try again next frame
                if traceInput then eprintfn "[wayland] RenderFrame: no free buffer"
        | _ -> ()

    /// Zero-copy present: render the app's raw cmd list into a dmabuf-backed FBO via the
    /// persistent GL backend, then attach the matching wl_buffer. No readback, no SHM copy.
    member private this.RenderFrameGlDirect() =
        // Never present a frame whose render size disagrees with the dmabuf size — a configure
        // may have moved width/height before ResizeGlDirect reconciled the buffers, and blitting
        // a new-size render into an old-size buffer produces a distorted frame.
        if glDirectActive && (width <> glBufW || height <> glBufH) then this.ResizeGlDirect()
        if not glDirectActive then this.RenderFrame() else
        match glBackend, onRender with
        | Some backend, Some render ->
            if traceInput then eprintfn "[gl] render attempt busy=[%s] fcbPending=%b needsRedraw=%b" (glBos |> Array.map (fun b -> if b.Busy then "1" else "0") |> String.concat "") frameCallbackPending needsRedraw
            match glBos |> Array.tryFind (fun b -> not b.Busy) with
            | Some bo ->
                needsRedraw <- false  // clear before render so RequestRedraw() in-callback re-arms
                let _sw = if traceInput then System.Diagnostics.Stopwatch.StartNew() else null
                let cmds = render width height
                let _tApp = if traceInput then _sw.Elapsed.TotalMilliseconds else 0.0
                // Rasterize into the persistent FBO (color texture + stencil), composite the
                // software fallback, then Y-flip-blit into this bo's dmabuf FBO.
                backend.Backend.Init width height
                backend.Backend.Submit cmds
                backend.Backend.Finish() |> ignore
                GlBlit.flippedTo bo.Fbo width height
                bo.Busy <- true
                if traceInput then
                    let t = _sw.Elapsed.TotalMilliseconds
                    eprintfn "[perf] frame(gldirect): app=%.1fms gl+present=%.1fms total=%.1fms" _tApp (t - _tApp) t

                this.Send(fun arr -> let b = Span arr in encodeWlSurfaceAttach b wlSurfaceId bo.WlBufferId 0 0)
                this.Send(fun arr -> let b = Span arr in encodeWlSurfaceDamageBuffer b wlSurfaceId 0 0 (int32 width) (int32 height))
                // Frame request is double-buffered state: send it BEFORE the commit that carries it.
                this.RequestFrameCallback()
                frameCallbackPending <- true
                lastPresentMs <- renderClock.ElapsedMilliseconds
                this.Send(fun arr -> let b = Span arr in encodeWlSurfaceCommit b wlSurfaceId)
            | None ->
                if traceInput then eprintfn "[wayland] RenderFrame(gl): no free buffer"
        | _ -> ()

    /// Request a frame callback for vsync pacing
    member private this.RequestFrameCallback() =
        callbackId <- client.AllocId()
        client.RegisterObject(callbackId, "wl_callback")
        this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceFrame buf wlSurfaceId callbackId)

    /// Get seat input devices
    member private this.HandleSeatCapabilities(caps: uint32) =
        let hasPointer = caps &&& (uint32 WlSeatCapability.Pointer) <> 0u
        let hasKeyboard = caps &&& (uint32 WlSeatCapability.Keyboard) <> 0u

        if hasPointer && wlPointerId = 0u then
            wlPointerId <- client.AllocId()
            client.RegisterObject(wlPointerId, "wl_pointer")
            this.Send(fun arr -> let buf = Span arr in encodeWlSeatGetPointer buf seatId wlPointerId)

        if hasKeyboard && wlKeyboardId = 0u then
            wlKeyboardId <- client.AllocId()
            client.RegisterObject(wlKeyboardId, "wl_keyboard")
            this.Send(fun arr -> let buf = Span arr in encodeWlSeatGetKeyboard buf seatId wlKeyboardId)
        elif not hasKeyboard && wlKeyboardId <> 0u then
            this.StopRepeat()
            xkb.Clear()
            emitInput (ModifiersChanged(false, false, false))
            if seatVersion >= 3u then
                this.Send(fun arr -> encodeWlKeyboardRelease (Span arr) wlKeyboardId)
            wlKeyboardId <- 0u

        // Create text input object if manager is available
        if textInputManagerId <> 0u && textInputId = 0u then
            textInputId <- client.AllocId()
            client.RegisterObject(textInputId, "zwp_text_input_v3")
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputManagerV3GetTextInput buf textInputManagerId textInputId seatId)

        // Create cursor shape device if manager is available
        if cursorShapeManagerId <> 0u && cursorShapeDeviceId = 0u && wlPointerId <> 0u then
            cursorShapeDeviceId <- client.AllocId()
            client.RegisterObject(cursorShapeDeviceId, "wp_cursor_shape_device_v1")
            this.Send(fun arr -> let buf = Span arr in encodeWpCursorShapeManagerV1GetPointer buf cursorShapeManagerId cursorShapeDeviceId wlPointerId)

    /// Main event dispatcher
    member private this.HandleEvent(objectId: uint32, iface: string, opcode: int, payloadData: byte[] * int * int, fds: int list) =
        let payloadArr, payloadOffset, payloadLen = payloadData
        let payload = ReadOnlySpan<byte>(payloadArr, payloadOffset, payloadLen)
        match iface with
        | "wl_display" ->
            match decodeWlDisplayEvent payload opcode with
            | Some (WlDisplayEvent.Error(objId, code, message)) ->
                failwithf "Wayland protocol error on object %d (code %d): %s" objId code message
            | _ -> ()
        | "wl_registry" ->
            match decodeWlRegistryEvent payload opcode with
            | Some (WlRegistryEvent.Global(name, ifaceName, version)) ->
                this.HandleRegistryGlobal(name, ifaceName, version)
            | Some (WlRegistryEvent.GlobalRemove _) -> ()
            | None -> ()

        | "wl_callback" ->
            match decodeWlCallbackEvent payload opcode with
            | Some (WlCallbackEvent.Done _serial) ->
                if objectId = registrySyncId then
                    if compositorId = 0u || shmGlobalId = 0u || xdgWmBaseId = 0u then
                        failwith "Wayland display does not provide wl_compositor, wl_shm and xdg_wm_base"
                    this.CreateSurface()
                elif objectId = callbackId then
                    if traceInput then eprintfn "[wayland] frame done needsRedraw=%b" needsRedraw
                    frameCallbackPending <- false
                    // Frame callback fired - render next frame if needed
                    if needsRedraw then
                        this.RenderFrame()
            | None -> ()

        | "wl_buffer" ->
            match decodeWlBufferEvent payload opcode with
            | Some WlBufferEvent.Release ->
                // Release the buffer - mark as available
                if glDirectActive then
                    for bo in glBos do if bo.WlBufferId = objectId then bo.Busy <- false
                    if traceInput then eprintfn "[gl] buffer release; busy now=[%s] needsRedraw=%b fcbPending=%b" (glBos |> Array.map (fun b -> if b.Busy then "1" else "0") |> String.concat "") needsRedraw frameCallbackPending
                    if needsRedraw && this.PacingReady() then this.RenderFrame()
                else
                    match shmPool with
                    | Some pool ->
                        if objectId = wlBufferIds.[0] then pool.ReleaseBuffer(0)
                        elif objectId = wlBufferIds.[1] then pool.ReleaseBuffer(1)
                        // A frame skipped for lack of a free buffer can go out now.
                        if needsRedraw && this.PacingReady() then this.RenderFrame()
                    | None -> ()
            | None -> ()

        | "wl_shm" ->
            match decodeWlShmEvent payload opcode with
            | Some (WlShmEvent.Format _fmt) -> () // We know we want ARGB8888
            | None -> ()

        | "wl_seat" ->
            match decodeWlSeatEvent payload opcode with
            | Some (WlSeatEvent.Capabilities caps) ->
                this.HandleSeatCapabilities(caps)
            | Some (WlSeatEvent.Name _) -> ()
            | None -> ()

        | "xdg_wm_base" ->
            match decodeXdgWmBaseEvent payload opcode with
            | Some (XdgWmBaseEvent.Ping serial) ->
                this.Send(fun arr -> let buf = Span arr in encodeXdgWmBasePong buf xdgWmBaseId serial)
            | None -> ()

        | "xdg_surface" ->
            match decodeXdgSurfaceEvent payload opcode with
            | Some (XdgSurfaceEvent.Configure serial) ->
                lastConfigureSerial <- serial
                this.Send(fun arr -> let buf = Span arr in encodeXdgSurfaceAckConfigure buf xdgSurfaceId serial)

                if not configured then
                    configured <- true
                    // Try the zero-copy GL-direct path first; fall back to an SHM pool.
                    if not (this.TryInitGlDirect()) then this.CreateShmPool()
                elif pendingConfigure then
                    pendingConfigure <- false
                    if glDirectActive then this.ResizeGlDirect() else this.RecreateShmPool()

                // Render first frame
                this.RenderFrame()
            | None -> ()

        | "xdg_toplevel" ->
            match decodeXdgToplevelEvent payload opcode with
            | Some (XdgToplevelEvent.Configure(w, h, states)) ->
                if w > 0 && h > 0 && (w <> width || h <> height) then
                    width <- w
                    height <- h
                    pendingConfigure <- true
                    emitInput (Resize(width, height))
                // xdg_toplevel.state is an array of uint32; activated = 4. This is the
                // authoritative "window is active" signal (what GTK uses), and unlike
                // wl_keyboard.enter/leave it tracks focus-follows-mouse correctly.
                let mutable activated = false
                let mutable isMaximized' = false
                let mutable i = 0
                while i + 4 <= states.Length do
                    let st = System.BitConverter.ToUInt32(states, i)
                    if st = 4u then activated <- true
                    if st = 1u then isMaximized' <- true
                    i <- i + 4
                isMaximized <- isMaximized'
                if activated <> windowActivated then
                    windowActivated <- activated
                    if traceInput then eprintfn "[wayland] xdg activated=%b" activated
                    emitInput (FocusChange activated)
                    // Becoming visible is a recomposite point: any frame callback that stalled while
                    // we were occluded will never arrive, so drop it and force one frame. This both
                    // updates content changed while hidden and restarts callback pacing.
                    if activated && configured then
                        frameCallbackPending <- false
                        this.RenderFrame()
            | Some (XdgToplevelEvent.Close) ->
                emitInput InputEvent.Close
                running <- false
            | _ -> ()

        | "wl_pointer" ->
            match decodeWlPointerEvent payload opcode with
            | Some (WlPointerEvent.Motion(_time, surfaceX, surfaceY)) ->
                // Wayland fixed-point 24.8 to float
                mouseX <- float surfaceX / 256.0
                mouseY <- float surfaceY / 256.0
                emitInput (MouseMove(mouseX, mouseY))
                // Don't auto-set needsRedraw — app calls RequestRedraw() when needed
            | Some (WlPointerEvent.Button(serial, _time, button, state)) ->
                let pressed = state = (uint32 WlPointerButtonState.Pressed)
                if pressed then lastButtonSerial <- serial
                if traceInput then eprintfn "[wayland] button %d pressed=%b at %.0f,%.0f" button pressed mouseX mouseY
                // Linux BTN_LEFT = 0x110
                let btn = int button - 0x110
                emitInput (MouseButton(btn, pressed, mouseX, mouseY))
                this.ScheduleRedraw()
            | Some (WlPointerEvent.Axis(_time, axis, value)) ->
                let v = float value / 256.0
                if axis = (uint32 WlPointerAxis.VerticalScroll) then
                    emitInput (MouseScroll(0.0, v))
                else
                    emitInput (MouseScroll(v, 0.0))
                this.ScheduleRedraw()
            | Some (WlPointerEvent.Enter(serial, _surface, surfaceX, surfaceY)) ->
                if traceInput then eprintfn "[wayland] pointer enter"
                pointerEnterSerial <- serial
                mouseX <- float surfaceX / 256.0
                mouseY <- float surfaceY / 256.0
                // Re-apply current cursor shape on enter (compositor resets cursor on enter)
                if cursorShapeDeviceId <> 0u then
                    let shape = cursorShape currentCursorName
                    this.Send(fun arr -> let buf = Span arr in encodeWpCursorShapeDeviceV1SetShape buf cursorShapeDeviceId pointerEnterSerial shape)
                emitInput (MouseMove(mouseX, mouseY))
            | Some (WlPointerEvent.Leave _) ->
                if traceInput then eprintfn "[wayland] pointer leave"
                emitInput MouseLeave
            | Some (WlPointerEvent.Frame) -> ()
            | _ -> ()

        | "wl_keyboard" ->
            match decodeWlKeyboardEvent payload opcode with
            | Some (WlKeyboardEvent.Key(_serial, _time, key, state)) ->
                let pressed = state = (uint32 WlKeyboardKeyState.Pressed)
                if traceInput then eprintfn "[wayland] key %d pressed=%b" key pressed
                let keycode = int key + 8  // Linux evdev to X11 keycode
                let keysym = xkb.KeysymOf(uint32 keycode)
                if traceInput then eprintfn "[wayland]   keysym=0x%x" keysym
                if pressed then
                    emitInput (KeyDown(keycode, keysym))
                    this.StartRepeat(key)
                else
                    if repeatKey = Some key then this.StopRepeat()
                    emitInput (KeyUp(keycode, keysym))
                this.ScheduleRedraw()
            | Some (WlKeyboardEvent.Keymap(format, _fd, size)) ->
                this.StopRepeat()
                xkb.Clear()
                // The keymap fd travels in the message's ancillary data, not the payload, so take
                // it from the fd list (the generated decoder can only place -1 there).
                let fd = match fds with f :: _ -> f | [] -> -1
                // format 1 = XKB_KEYMAP_FORMAT_TEXT_V1; the fd is a read-only NUL-terminated blob.
                if format = 1u && fd >= 0 then
                    let ptr = KeymapNative.mmap(0n, unativeint size, KeymapNative.PROT_READ, KeymapNative.MAP_PRIVATE, fd, 0L)
                    if ptr <> -1n then
                        xkb.LoadKeymap ptr
                        KeymapNative.munmap(ptr, unativeint size) |> ignore
                    if traceInput then eprintfn "[wayland] keymap loaded (%d bytes, ok=%b)" size xkb.HasKeymap
                if fd >= 0 then KeymapNative.close fd |> ignore
            | Some (WlKeyboardEvent.RepeatInfo(rate, delay)) ->
                repeatRateHz <- rate
                repeatDelayMs <- delay
                if rate <= 0 then this.StopRepeat()
            | Some (WlKeyboardEvent.Enter _) ->
                if traceInput then eprintfn "[wayland] keyboard enter"
            | Some (WlKeyboardEvent.Leave _) ->
                if traceInput then eprintfn "[wayland] keyboard leave"
                this.StopRepeat()
                xkb.UpdateMask(0u, 0u, 0u, 0u)
                // Spec: on leave the client must treat all keys and modifiers as released.
                emitInput (ModifiersChanged(false, false, false))
            | Some (WlKeyboardEvent.Modifiers(_serial, depressed, latched, locked, group)) ->
                xkb.UpdateMask(depressed, latched, locked, group)
                emitInput (ModifiersChanged(xkb.ShiftActive, xkb.CtrlActive, xkb.AltActive))
            | _ -> ()

        | "zwp_text_input_v3" ->
            match decodeZwpTextInputV3Event payload opcode with
            | Some (ZwpTextInputV3Event.Enter _surface) ->
                eprintfn "[wayland] text-input enter"
            | Some (ZwpTextInputV3Event.Leave _surface) ->
                eprintfn "[wayland] text-input leave"
            | Some (ZwpTextInputV3Event.PreeditString(text, cursorBegin, cursorEnd)) ->
                pendingPreeditText <- text
                pendingPreeditCursorBegin <- cursorBegin
                pendingPreeditCursorEnd <- cursorEnd
            | Some (ZwpTextInputV3Event.CommitString text) ->
                if traceInput then eprintfn "[wayland] text-input commit %A" text
                pendingCommitText <- text
            | Some (ZwpTextInputV3Event.DeleteSurroundingText(before, after)) ->
                pendingDeleteBefore <- before
                pendingDeleteAfter <- after
            | Some (ZwpTextInputV3Event.Done serial) ->
                textInputSerial <- serial
                match this.OnTextEvent with
                | Some handler ->
                    match pendingCommitText with
                    | Some text -> handler "commit" text 0
                    | None -> ()
                    match pendingPreeditText with
                    | Some text when text.Length > 0 ->
                        handler "preedit" text (max 0 pendingPreeditCursorBegin)
                    | Some _ | None ->
                        if pendingCommitText.IsSome then
                            handler "preedit_end" "" 0
                | None -> ()
                pendingPreeditText <- None
                pendingPreeditCursorBegin <- 0
                pendingPreeditCursorEnd <- 0
                pendingCommitText <- None
                pendingDeleteBefore <- 0u
                pendingDeleteAfter <- 0u
                this.ScheduleRedraw()
            | None -> ()

        | _ -> ()

    interface IWindow with
        member this.Run(inputHandler, renderHandler) =
            onInput <- Some inputHandler
            onRender <- Some renderHandler

            // Connect to Wayland
            client.Connect()

            // Set up event handler
            client.OnEvent(fun objId iface opcode payloadData fds ->
                this.HandleEvent(objId, iface, opcode, payloadData, fds))

            // Get registry
            registryId <- client.AllocId()
            client.RegisterObject(registryId, "wl_registry")
            this.Send(fun arr -> let buf = Span arr in encodeWlDisplayGetRegistry buf 1u registryId)

            // Sync to ensure we get all globals
            registrySyncId <- client.AllocId()
            client.RegisterObject(registrySyncId, "wl_callback")
            this.Send(fun arr -> let buf = Span arr in encodeWlDisplaySync buf 1u registrySyncId)

            // Start receiving
            client.SubmitRecv()

            running <- true

            // Watchdog for a lost frame callback while the surface is still visible (no activation
            // event will arrive to recover). Fires rarely; bounded to a single forced commit.
            loop.AddTimer(200, fun () ->
                if configured && needsRedraw then
                    if not frameCallbackPending then this.RenderFrame()
                    elif renderClock.ElapsedMilliseconds - lastPresentMs > 1000L then
                        frameCallbackPending <- false
                        this.RenderFrame()
                true) |> ignore

            // Register eventfd for wake-up; also where timeouts posted from other threads are
            // moved onto the loop (its source table is not thread-safe).
            loop.AddFd(wakeFd, PollFlags.In, fun (_fd, _flags, _mem) ->
                WindowNative.drain wakeFd
                this.DrainPostedTimeouts()
            ) |> ignore

            while running do
                loop.Dispatch(1000) |> ignore

            // Release GL-direct GPU resources (best-effort; process exit would free them too).
            this.TeardownGlDirect()

        member this.RequestRedraw() =
            this.ScheduleRedraw()

        /// Thread-safe: may be called from any thread (Wisp's uiPost marshals background work
        /// through it). The timer is created on the loop thread after a wake-up.
        member this.SetTimeout(delayMs, callback) =
            let id =
                lock timeoutLock (fun () ->
                    let id = nextTimeoutId
                    nextTimeoutId <- nextTimeoutId + 1
                    pendingTimeouts.Add(id, (delayMs, callback))
                    id)
            WindowNative.wake wakeFd
            id

        member _.ClearTimeout(id) =
            let source =
                lock timeoutLock (fun () ->
                    pendingTimeouts.Remove(id) |> ignore
                    match timeoutSources.TryGetValue(id) with
                    | true, source -> timeoutSources.Remove(id) |> ignore; Some source
                    | _ -> None)
            match source with Some s -> loop.RemoveSource(s) | None -> ()

        member _.Close() =
            running <- false
            loop.Terminate()

        member this.SetCursor(name) =
            if name <> currentCursorName then
                currentCursorName <- name
                if cursorShapeDeviceId <> 0u && pointerEnterSerial <> 0u then
                    let shape = cursorShape name
                    this.Send(fun arr -> let buf = Span arr in encodeWpCursorShapeDeviceV1SetShape buf cursorShapeDeviceId pointerEnterSerial shape)

        member _.HasServerDecorations = toplevelDecorationId <> 0u

        member this.InteractiveMove() =
            if lastButtonSerial <> 0u then
                this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelMove buf xdgToplevelId seatId lastButtonSerial)

        member this.SetMinimized() =
            this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelSetMinimized buf xdgToplevelId)

        member this.ToggleMaximize() =
            if isMaximized then
                this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelUnsetMaximized buf xdgToplevelId)
            else
                this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelSetMaximized buf xdgToplevelId)

        member this.SetTitle(t) =
            this.Send(fun arr -> let buf = Span arr in encodeXdgToplevelSetTitle buf xdgToplevelId t)
            this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceCommit buf wlSurfaceId)

    /// Create a Wayland window
    static member Create(title, width, height) : IWindow =
        WaylandWindow(title, width, height) :> IWindow
