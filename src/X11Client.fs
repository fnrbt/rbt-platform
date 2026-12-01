/// Pure F# X11 client over Unix socket with io_uring I/O
module Rbt.Platform.X11Client

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop
open Rbt.EventLoop.EventLoop

#nowarn "9"

// ============================================================================
// Unix socket interop (same pattern as WaylandClient)
// ============================================================================

module private Unix =
    [<Literal>]
    let AF_UNIX = 1
    [<Literal>]
    let SOCK_STREAM = 1
    [<Literal>]
    let SOCK_CLOEXEC = 0x80000

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type SockaddrUn =
        val mutable SunFamily: uint16
        [<MarshalAs(UnmanagedType.ByValTStr, SizeConst = 108)>]
        val mutable SunPath: string

    [<DllImport("libc", SetLastError = true)>]
    extern int socket(int domain, int ``type``, int protocol)

    [<DllImport("libc", SetLastError = true)>]
    extern int connect(int sockfd, SockaddrUn& addr, int addrlen)

    [<DllImport("libc", SetLastError = true)>]
    extern int close(int fd)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint send(int sockfd, nativeint buf, unativeint len, int flags)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint recv(int sockfd, nativeint buf, unativeint len, int flags)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint sendmsg(int sockfd, nativeint msg, int flags)

    // sendmsg structures for fd passing
    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Iovec =
        val mutable Base: nativeint
        val mutable Len: unativeint

    [<Struct; StructLayout(LayoutKind.Sequential)>]
    type Msghdr =
        val mutable Name: nativeint
        val mutable NameLen: uint32
        val mutable Iov: nativeint
        val mutable IovLen: unativeint
        val mutable Control: nativeint
        val mutable ControlLen: unativeint
        val mutable Flags: int32

    [<Literal>]
    let SOL_SOCKET = 1
    [<Literal>]
    let SCM_RIGHTS = 1

    let CMSG_ALIGN (len: int) = (len + 7) &&& ~~~7
    let CMSG_SPACE (len: int) = CMSG_ALIGN(16) + CMSG_ALIGN(len)
    let CMSG_DATA_OFFSET = CMSG_ALIGN(16)

// ============================================================================
// X11 wire protocol helpers
// ============================================================================

module X11 =
    let [<Literal>] CreateWindow = 1uy
    let [<Literal>] MapWindow = 8uy
    let [<Literal>] InternAtom = 16uy
    let [<Literal>] ChangeProperty = 18uy
    let [<Literal>] QueryPointer = 38uy
    let [<Literal>] CreateGC = 55uy
    let [<Literal>] QueryExtension = 98uy

    let [<Literal>] KeyPress = 2uy
    let [<Literal>] KeyRelease = 3uy
    let [<Literal>] ButtonPress = 4uy
    let [<Literal>] ButtonRelease = 5uy
    let [<Literal>] MotionNotify = 6uy
    let [<Literal>] EnterNotify = 7uy
    let [<Literal>] LeaveNotify = 8uy
    let [<Literal>] FocusIn = 9uy
    let [<Literal>] FocusOut = 10uy
    let [<Literal>] Expose = 12uy
    let [<Literal>] ConfigureNotify = 22uy
    let [<Literal>] ClientMessage = 33uy

    let [<Literal>] ShmQueryVersion = 0uy
    let [<Literal>] ShmDetach = 2uy
    let [<Literal>] ShmPutImage = 3uy
    let [<Literal>] ShmAttachFd = 6uy

    let inline writeU16 (buf: byte[]) (off: int) (v: uint16) =
        buf.[off] <- byte v
        buf.[off+1] <- byte (v >>> 8)

    let inline writeU32 (buf: byte[]) (off: int) (v: uint32) =
        buf.[off] <- byte v
        buf.[off+1] <- byte (v >>> 8)
        buf.[off+2] <- byte (v >>> 16)
        buf.[off+3] <- byte (v >>> 24)

    let inline writeI16 (buf: byte[]) (off: int) (v: int16) =
        writeU16 buf off (uint16 v)

    let inline readU16 (buf: byte[]) (off: int) : uint16 =
        uint16 buf.[off] ||| (uint16 buf.[off+1] <<< 8)

    let inline readU32 (buf: byte[]) (off: int) : uint32 =
        uint32 buf.[off] ||| (uint32 buf.[off+1] <<< 8)
        ||| (uint32 buf.[off+2] <<< 16) ||| (uint32 buf.[off+3] <<< 24)

    let inline readI16 (buf: byte[]) (off: int) : int16 =
        int16 (readU16 buf off)

    let inline pad4 (len: int) = (len + 3) &&& ~~~3

// ============================================================================
// X11 setup record
// ============================================================================

type X11Setup = {
    ResourceIdBase: uint32
    ResourceIdMask: uint32
    RootWindow: uint32
    RootVisual: uint32
    RootDepth: byte
    BlackPixel: uint32
}

// ============================================================================
// X11 client connection
// ============================================================================

type X11Client(loop: IoUringEventLoop) =
    let mutable fd = -1
    let mutable setup = Unchecked.defaultof<X11Setup>
    let mutable nextXid = 1u

    // Pinned buffers for io_uring
    let recvBuf = Array.zeroCreate<byte> 32768
    let recvPin = GCHandle.Alloc(recvBuf, GCHandleType.Pinned)
    let sendBuf = Array.zeroCreate<byte> 65536
    let sendPin = GCHandle.Alloc(sendBuf, GCHandleType.Pinned)

    // Send cursor: each request is encoded at sendBuf[sendPos..].
    // After Send(), sendPos advances so the next request doesn't clobber it.
    // Reset to 0 when all in-flight writes complete.
    let mutable sendPos = 0
    let mutable sendInFlight = 0

    // iovec + msghdr for sendmsg (fd passing for SHM AttachFd)
    let sendIov = Array.zeroCreate<Unix.Iovec> 1
    let sendIovPin = GCHandle.Alloc(sendIov, GCHandleType.Pinned)
    let sendMsghdr = Array.zeroCreate<Unix.Msghdr> 1
    let sendMsgPin = GCHandle.Alloc(sendMsghdr, GCHandleType.Pinned)
    let sendCmsgBuf = Array.zeroCreate<byte> 256
    let sendCmsgPin = GCHandle.Alloc(sendCmsgBuf, GCHandleType.Pinned)

    // Stream reassembly
    let mutable recvFilled = 0

    // Reply matching: seq → callback(buf, offset, totalLen)
    let pendingReplies = System.Collections.Generic.Dictionary<uint16, byte[] -> int -> int -> unit>()

    // Request sequence counter (wrapping)
    let mutable seqNum = 0us

    // Event handler: (evType, buf, offset) — in-place
    let mutable eventHandler: (byte -> byte[] -> int -> unit) option = None

    member private _.CompleteSend() =
        sendInFlight <- sendInFlight - 1
        if sendInFlight = 0 then sendPos <- 0

    /// Parse $DISPLAY and connect to X server
    member _.Connect() =
        let display =
            Environment.GetEnvironmentVariable("DISPLAY")
            |> Option.ofObj
            |> Option.defaultValue ":0"

        let colonIdx = display.IndexOf(':')
        let displayNum =
            if colonIdx >= 0 then
                let rest = display.Substring(colonIdx + 1)
                let dotIdx = rest.IndexOf('.')
                let numStr = if dotIdx >= 0 then rest.Substring(0, dotIdx) else rest
                match Int32.TryParse(numStr) with
                | true, n -> n
                | _ -> 0
            else 0

        let socketPath = sprintf "/tmp/.X11-unix/X%d" displayNum

        fd <- Unix.socket(Unix.AF_UNIX, Unix.SOCK_STREAM ||| Unix.SOCK_CLOEXEC, 0)
        if fd < 0 then
            failwithf "Failed to create socket: errno %d" (Marshal.GetLastWin32Error())

        let mutable addr = Unix.SockaddrUn()
        addr.SunFamily <- uint16 Unix.AF_UNIX
        addr.SunPath <- socketPath

        let ret = Unix.connect(fd, &addr, 110)
        if ret < 0 then
            Unix.close(fd) |> ignore
            fd <- -1
            failwithf "Failed to connect to %s: errno %d" socketPath (Marshal.GetLastWin32Error())

        // Send X11 setup request (little-endian, protocol 11.0, no auth)
        let setupReq = Array.zeroCreate<byte> 12
        setupReq.[0] <- 0x6Cuy  // little-endian byte order
        X11.writeU16 setupReq 2 11us
        X11.writeU16 setupReq 4 0us

        let setupPin = GCHandle.Alloc(setupReq, GCHandleType.Pinned)
        try
            let sent = Unix.send(fd, setupPin.AddrOfPinnedObject(), unativeint setupReq.Length, 0)
            if int sent <> setupReq.Length then
                failwith "Failed to send X11 setup request"
        finally
            setupPin.Free()

        // Read setup response
        let respBuf = Array.zeroCreate<byte> 4096
        let respPin = GCHandle.Alloc(respBuf, GCHandleType.Pinned)
        try
            let mutable totalRead = 0
            while totalRead < 8 do
                let n = int (Unix.recv(fd, respPin.AddrOfPinnedObject() + nativeint totalRead,
                                       unativeint (respBuf.Length - totalRead), 0))
                if n <= 0 then failwith "X11 setup: connection closed"
                totalRead <- totalRead + n

            let status = respBuf.[0]
            if status <> 1uy then
                failwithf "X11 connection failed: status=%d" (int status)

            let additionalLen = int (X11.readU16 respBuf 6) * 4
            let totalNeeded = 8 + additionalLen

            while totalRead < totalNeeded do
                let n = int (Unix.recv(fd, respPin.AddrOfPinnedObject() + nativeint totalRead,
                                       unativeint (respBuf.Length - totalRead), 0))
                if n <= 0 then failwith "X11 setup: connection closed during read"
                totalRead <- totalRead + n

            // Parse setup success:
            // [0]=status [1]=pad [2-3]=major [4-5]=minor [6-7]=additional-length
            // [8-11]=release [12-15]=id-base [16-19]=id-mask
            // [20-23]=motion-buf [24-25]=vendor-len [26-27]=max-request
            // [28]=roots-len [29]=formats-len [30..39]=misc+pad
            // Then vendor(padded), formats, screens
            let idBase = X11.readU32 respBuf 12
            let idMask = X11.readU32 respBuf 16
            let vendorLen = int (X11.readU16 respBuf 24)
            let pixmapFormatsLen = int respBuf.[29]
            let vendorPadded = X11.pad4 vendorLen
            let screenOffset = 40 + vendorPadded + pixmapFormatsLen * 8

            let rootWindow = X11.readU32 respBuf screenOffset
            let blackPixel = X11.readU32 respBuf (screenOffset + 12)
            let rootVisual = X11.readU32 respBuf (screenOffset + 32)
            let rootDepth = respBuf.[screenOffset + 38]

            setup <- {
                ResourceIdBase = idBase
                ResourceIdMask = idMask
                RootWindow = rootWindow
                RootVisual = rootVisual
                RootDepth = rootDepth
                BlackPixel = blackPixel
            }
        finally
            respPin.Free()

    /// Generate a new X resource ID
    member _.GenerateId() : uint32 =
        let id = setup.ResourceIdBase ||| (nextXid &&& setup.ResourceIdMask)
        nextXid <- nextXid + 1u
        id

    /// Set event handler: (evType, buf, offset) — parse in-place from recvBuf
    member _.OnEvent(handler: byte -> byte[] -> int -> unit) =
        eventHandler <- Some handler

    /// Expose pinned send buffer for direct encoding
    member _.SendBuf = sendBuf

    /// Current write position in sendBuf — callers encode at sendBuf[SendPos..]
    member _.SendPos = sendPos

    /// Expose setup info
    member _.Setup = setup

    /// Expose fd
    member _.Fd = fd

    /// Send. Data was encoded at sendBuf[sendPos..sendPos+len-1] by caller.
    member this.Send(len: int) =
        seqNum <- seqNum + 1us
        let pos = sendPos
        sendPos <- pos + len
        sendInFlight <- sendInFlight + 1
        loop.SubmitOp(
            (fun sqe ->
                let mutable s = NativePtr.read sqe
                s.Opcode <- IoUringOp.Write
                s.Fd <- fd
                s.Addr <- uint64 (sendPin.AddrOfPinnedObject() + nativeint pos)
                s.Len <- uint32 len
                NativePtr.write sqe s),
            (fun res ->
                this.CompleteSend()
                if res < 0 then
                    eprintfn "X11 write error: %d" res)
        ) |> ignore

    /// Send with reply callback. Registers callback keyed by seqNum.
    member this.SendWithReply(len: int, callback: byte[] -> int -> int -> unit) =
        seqNum <- seqNum + 1us
        let seq = seqNum
        pendingReplies.[seq] <- callback
        let pos = sendPos
        sendPos <- pos + len
        sendInFlight <- sendInFlight + 1
        loop.SubmitOp(
            (fun sqe ->
                let mutable s = NativePtr.read sqe
                s.Opcode <- IoUringOp.Write
                s.Fd <- fd
                s.Addr <- uint64 (sendPin.AddrOfPinnedObject() + nativeint pos)
                s.Len <- uint32 len
                NativePtr.write sqe s),
            (fun res ->
                this.CompleteSend()
                if res < 0 then
                    eprintfn "X11 write error: %d" res
                    pendingReplies.Remove(seq) |> ignore)
        ) |> ignore

    /// Send with fd passing via synchronous sendmsg (for SHM AttachFd).
    /// Synchronous to avoid shared iov/msghdr state corruption when called multiple times.
    member _.SendWithFds(len: int, fds: int list) =
        seqNum <- seqNum + 1us
        // Data was encoded at sendBuf[sendPos..sendPos+len-1] by caller.
        // Use synchronous sendmsg so each call completes before the next reuses shared state.
        sendIov.[0].Base <- sendPin.AddrOfPinnedObject() + nativeint sendPos
        sendIov.[0].Len <- unativeint len

        sendMsghdr.[0].Name <- 0n
        sendMsghdr.[0].NameLen <- 0u
        sendMsghdr.[0].Iov <- sendIovPin.AddrOfPinnedObject()
        sendMsghdr.[0].IovLen <- 1un

        if fds.IsEmpty then
            sendMsghdr.[0].Control <- 0n
            sendMsghdr.[0].ControlLen <- 0un
        else
            let fdBytes = fds.Length * 4
            let cmsgLen = Unix.CMSG_DATA_OFFSET + fdBytes
            let cmsgSpace = Unix.CMSG_SPACE(fdBytes)
            Array.Clear(sendCmsgBuf, 0, cmsgSpace)
            BitConverter.GetBytes(int64 cmsgLen).CopyTo(sendCmsgBuf, 0)
            BitConverter.GetBytes(Unix.SOL_SOCKET).CopyTo(sendCmsgBuf, 8)
            BitConverter.GetBytes(Unix.SCM_RIGHTS).CopyTo(sendCmsgBuf, 12)
            for i in 0 .. fds.Length - 1 do
                BitConverter.GetBytes(fds.[i]).CopyTo(sendCmsgBuf, Unix.CMSG_DATA_OFFSET + i * 4)
            sendMsghdr.[0].Control <- sendCmsgPin.AddrOfPinnedObject()
            sendMsghdr.[0].ControlLen <- unativeint cmsgSpace

        sendMsghdr.[0].Flags <- 0

        let ret = Unix.sendmsg(fd, sendMsgPin.AddrOfPinnedObject(), 0)
        if int ret < 0 then
            eprintfn "X11 sendmsg error: errno %d" (Marshal.GetLastWin32Error())

    /// Submit io_uring READ into recvBuf at offset recvFilled
    member this.SubmitRecv() =
        loop.SubmitOp(
            (fun sqe ->
                let mutable s = NativePtr.read sqe
                s.Opcode <- IoUringOp.Read
                s.Fd <- fd
                s.Addr <- uint64 (recvPin.AddrOfPinnedObject() + nativeint recvFilled)
                s.Len <- uint32 (recvBuf.Length - recvFilled)
                NativePtr.write sqe s),
            (fun res ->
                if res > 0 then
                    this.ProcessRecv(res)
                    this.SubmitRecv()
                elif res = 0 then
                    eprintfn "X11 connection closed"
                else
                    eprintfn "X11 read error: %d" res)
        ) |> ignore

    /// Zero-copy in-place parsing of X11 wire protocol
    member private _.ProcessRecv(bytesReceived: int) =
        recvFilled <- recvFilled + bytesReceived
        let mutable offset = 0

        while offset < recvFilled do
            let remaining = recvFilled - offset
            let byte0 = recvBuf.[offset]

            if byte0 = 0uy then
                // Error response (32 bytes)
                if remaining < 32 then
                    offset <- recvFilled
                else
                    let errCode = recvBuf.[offset + 1]
                    let errSeq = X11.readU16 recvBuf (offset + 2)
                    let errBadId = X11.readU32 recvBuf (offset + 4)
                    let errMinor = X11.readU16 recvBuf (offset + 8)
                    let errMajor = recvBuf.[offset + 10]
                    eprintfn "[X11] Error: code=%d seq=%d bad=%d major=%d minor=%d" errCode (int errSeq) errBadId (int errMajor) (int errMinor)
                    pendingReplies.Remove(errSeq) |> ignore
                    offset <- offset + 32

            elif byte0 = 1uy then
                // Reply (32 + extra)
                if remaining < 32 then
                    offset <- recvFilled
                else
                    let extraLen = X11.readU32 recvBuf (offset + 4)
                    let totalLen = 32 + int extraLen * 4
                    if remaining < totalLen then
                        offset <- recvFilled
                    else
                        let replySeq = X11.readU16 recvBuf (offset + 2)
                        match pendingReplies.TryGetValue(replySeq) with
                        | true, callback ->
                            callback recvBuf offset totalLen
                            pendingReplies.Remove(replySeq) |> ignore
                        | _ -> ()
                        offset <- offset + totalLen
            else
                // Event (32 bytes)
                if remaining < 32 then
                    offset <- recvFilled
                else
                    let evType = byte0 &&& 0x7Fuy
                    match eventHandler with
                    | Some handler -> handler evType recvBuf offset
                    | None -> ()
                    offset <- offset + 32

        // Shift remainder to front
        if offset > 0 && offset < recvFilled then
            Array.Copy(recvBuf, offset, recvBuf, 0, recvFilled - offset)
            recvFilled <- recvFilled - offset
        elif offset >= recvFilled then
            recvFilled <- 0

    /// Cleanup
    member _.Dispose() =
        if fd >= 0 then
            Unix.close(fd) |> ignore
            fd <- -1
        if recvPin.IsAllocated then recvPin.Free()
        if sendPin.IsAllocated then sendPin.Free()
        if sendIovPin.IsAllocated then sendIovPin.Free()
        if sendMsgPin.IsAllocated then sendMsgPin.Free()
        if sendCmsgPin.IsAllocated then sendCmsgPin.Free()

    interface IDisposable with
        member this.Dispose() = this.Dispose()
