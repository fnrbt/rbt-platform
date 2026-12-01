/// Pure F# Wayland client over Unix socket with io_uring I/O
module Rbt.Platform.WaylandClient

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop
open Rbt.EventLoop.EventLoop
open Rbt.Platform.WlProtocol

#nowarn "9"

// ============================================================================
// Unix socket interop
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

    // sendmsg/recvmsg structures for fd passing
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

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint sendmsg(int fd, nativeint msg, int flags)

    // cmsg constants
    [<Literal>]
    let SOL_SOCKET = 1
    [<Literal>]
    let SCM_RIGHTS = 1

    let CMSG_ALIGN (len: int) = (len + 7) &&& ~~~7
    let CMSG_SPACE (len: int) = CMSG_ALIGN(16) + CMSG_ALIGN(len) // cmsghdr is 16 bytes on 64-bit
    let CMSG_DATA_OFFSET = CMSG_ALIGN(16) // offset of data within cmsg

// ============================================================================
// Wayland client connection
// ============================================================================

type WlObject = {
    Id: uint32
    Interface: string
}

/// One in-flight sendmsg: pinned payload, iovec, msghdr and (optional) SCM_RIGHTS cmsg.
type SendSlot(data: byte[], len: int, fds: int list) =
    let dataPin = GCHandle.Alloc(data, GCHandleType.Pinned)
    let iov = Array.zeroCreate<Unix.Iovec> 1
    let iovPin = GCHandle.Alloc(iov, GCHandleType.Pinned)
    let msghdr = Array.zeroCreate<Unix.Msghdr> 1
    let msgPin = GCHandle.Alloc(msghdr, GCHandleType.Pinned)
    let cmsg = if fds.IsEmpty then null else Array.zeroCreate<byte> (Unix.CMSG_SPACE(fds.Length * 4))
    let cmsgPin = if isNull cmsg then Unchecked.defaultof<GCHandle> else GCHandle.Alloc(cmsg, GCHandleType.Pinned)
    do
        iov.[0].Base <- dataPin.AddrOfPinnedObject()
        iov.[0].Len <- unativeint len
        msghdr.[0].Name <- 0n
        msghdr.[0].NameLen <- 0u
        msghdr.[0].Iov <- iovPin.AddrOfPinnedObject()
        msghdr.[0].IovLen <- 1un
        msghdr.[0].Flags <- 0
        if isNull cmsg then
            msghdr.[0].Control <- 0n
            msghdr.[0].ControlLen <- 0un
        else
            let fdBytes = fds.Length * 4
            // cmsghdr: len (8 bytes), level (4 bytes), type (4 bytes), then fd data
            BitConverter.GetBytes(int64 (Unix.CMSG_DATA_OFFSET + fdBytes)).CopyTo(cmsg, 0)
            BitConverter.GetBytes(Unix.SOL_SOCKET).CopyTo(cmsg, 8)
            BitConverter.GetBytes(Unix.SCM_RIGHTS).CopyTo(cmsg, 12)
            fds |> List.iteri (fun i f -> BitConverter.GetBytes(f).CopyTo(cmsg, Unix.CMSG_DATA_OFFSET + i * 4))
            msghdr.[0].Control <- cmsgPin.AddrOfPinnedObject()
            msghdr.[0].ControlLen <- unativeint cmsg.Length
    member _.MsghdrAddr = msgPin.AddrOfPinnedObject()
    member _.Remaining = iov.[0].Len
    member _.Advance(written: nativeint) =
        iov.[0].Base <- iov.[0].Base + written
        iov.[0].Len <- iov.[0].Len - unativeint written
        msghdr.[0].Control <- 0n
        msghdr.[0].ControlLen <- 0un
    member _.Release() =
        dataPin.Free(); iovPin.Free(); msgPin.Free()
        if not (isNull cmsg) then cmsgPin.Free()

type WaylandClient(loop: IoUringEventLoop) =
    let mutable fd = -1
    let mutable nextId = 2u  // 1 is reserved for wl_display
    let mutable connected = false

    // Receive buffer (pinned for io_uring)
    let recvBuf = Array.zeroCreate<byte> 65536
    let mutable recvFilled = 0
    let recvPin = GCHandle.Alloc(recvBuf, GCHandleType.Pinned)


    // iovec + msghdr for recvmsg (pinned)
    let recvIov = Array.zeroCreate<Unix.Iovec> 1
    let recvIovPin = GCHandle.Alloc(recvIov, GCHandleType.Pinned)
    let recvMsghdr = Array.zeroCreate<Unix.Msghdr> 1
    let recvMsgPin = GCHandle.Alloc(recvMsghdr, GCHandleType.Pinned)

    // Ancillary data buffer for fd passing (recvmsg)
    let cmsgBuf = Array.zeroCreate<byte> 256
    let cmsgPin = GCHandle.Alloc(cmsgBuf, GCHandleType.Pinned)


    // Known objects and their interfaces
    let objects = System.Collections.Generic.Dictionary<uint32, string>()

    // Event callback
    let mutable eventHandler: (uint32 -> string -> int -> (byte[] * int * int) -> int list -> unit) option = None

    // Received fds from ancillary data
    let pendingFds = System.Collections.Generic.Queue<int>()

    /// Allocate a new client-side object ID
    member _.AllocId() =
        let id = nextId
        nextId <- nextId + 1u
        id

    /// Register an object's interface
    member _.RegisterObject(id: uint32, iface: string) =
        objects.[id] <- iface

    /// Connect to the Wayland display server
    member this.Connect() =
        let runtimeDir =
            Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")
            |> Option.ofObj
            |> Option.defaultWith (fun () -> failwith "XDG_RUNTIME_DIR not set")

        let displayName =
            Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")
            |> Option.ofObj
            |> Option.defaultValue "wayland-0"

        let socketPath = System.IO.Path.Combine(runtimeDir, displayName)

        fd <- Unix.socket(Unix.AF_UNIX, Unix.SOCK_STREAM ||| Unix.SOCK_CLOEXEC, 0)
        if fd < 0 then
            failwithf "Failed to create socket: errno %d" (Marshal.GetLastWin32Error())

        let mutable addr = Unix.SockaddrUn()
        addr.SunFamily <- uint16 Unix.AF_UNIX
        addr.SunPath <- socketPath

        let ret = Unix.connect(fd, &addr, 110)
        if ret < 0 then
            let errno = Marshal.GetLastWin32Error()
            Unix.close(fd) |> ignore
            fd <- -1
            failwithf "Failed to connect to %s: errno %d" socketPath errno

        objects.[1u] <- "wl_display"
        connected <- true

    /// Set the event handler callback
    /// Parameters: objectId, interface, opcode, payload (array, offset, length), list of received fds
    member _.OnEvent(handler: uint32 -> string -> int -> (byte[] * int * int) -> int list -> unit) =
        eventHandler <- Some handler

    /// Submit a recvmsg operation to io_uring
    member this.SubmitRecv() =
        // Set up iovec
        recvIov.[0].Base <- recvPin.AddrOfPinnedObject() + nativeint recvFilled
        recvIov.[0].Len <- unativeint (recvBuf.Length - recvFilled)

        // Set up msghdr
        recvMsghdr.[0].Name <- 0n
        recvMsghdr.[0].NameLen <- 0u
        recvMsghdr.[0].Iov <- recvIovPin.AddrOfPinnedObject()
        recvMsghdr.[0].IovLen <- 1un
        recvMsghdr.[0].Control <- cmsgPin.AddrOfPinnedObject()
        recvMsghdr.[0].ControlLen <- unativeint cmsgBuf.Length
        recvMsghdr.[0].Flags <- 0

        loop.SubmitOp(
            (fun sqe ->
                let mutable s = NativePtr.read sqe
                s.Opcode <- 10uy // IORING_OP_RECVMSG
                s.Fd <- fd
                s.Addr <- uint64 (recvMsgPin.AddrOfPinnedObject())
                s.Len <- 1u  // MSG_WAITALL not needed
                NativePtr.write sqe s),
            (fun res ->
                if res > 0 then
                    this.ProcessRecv(res)
                    // Re-submit for next message
                    this.SubmitRecv() |> ignore
                elif res = -4 then this.SubmitRecv()
                elif res = 0 then failwith "Wayland display disconnected"
                else failwithf "Wayland recvmsg failed: errno %d" -res)
        ) |> ignore

    /// Process received data
    member private this.ProcessRecv(bytesReceived: int) =
        // Extract fds from ancillary data
        let fds = this.ExtractFds()
        for f in fds do pendingFds.Enqueue(f)

        recvFilled <- recvFilled + bytesReceived
        let mutable offset = 0
        let mutable complete = true
        while complete && offset + 8 <= recvFilled do
            let objectId = BitConverter.ToUInt32(recvBuf, offset)
            let sizeAndOpcode = BitConverter.ToUInt32(recvBuf, offset + 4)
            let size = int (sizeAndOpcode >>> 16)
            let opcode = int (sizeAndOpcode &&& 0xFFFFu)

            if size < 8 || size % 4 <> 0 then failwithf "Invalid Wayland message length %d" size
            if offset + size > recvFilled then
                complete <- false
            else
                let payloadOffset = offset + 8
                let payloadLen = size - 8

                // Determine interface for this object
                let iface =
                    match objects.TryGetValue(objectId) with
                    | true, i -> i
                    | _ -> "unknown"

                // File descriptors are ordered independently of the byte stream.
                let msgFds =
                    match iface, opcode with
                    | "wl_keyboard", 0 | "wl_data_source", 1 -> [pendingFds.Dequeue()]
                    | _ -> []

                match eventHandler with
                | Some handler ->
                    handler objectId iface opcode (recvBuf, payloadOffset, payloadLen) msgFds
                | None -> for descriptor in msgFds do Unix.close(descriptor) |> ignore

                offset <- offset + size
                if iface = "wl_callback" && opcode = 0 then objects.Remove(objectId) |> ignore

        recvFilled <- recvFilled - offset
        if offset > 0 && recvFilled > 0 then
            Buffer.BlockCopy(recvBuf, offset, recvBuf, 0, recvFilled)

    /// Extract file descriptors from cmsg ancillary data
    member private _.ExtractFds() : int list =
        let controlLen = int recvMsghdr.[0].ControlLen
        if controlLen = 0 then []
        else
            let mutable fds = []
            let mutable offset = 0
            while offset + 16 <= controlLen do  // cmsghdr is at least 16 bytes
                let cmsgLen = BitConverter.ToInt64(cmsgBuf, offset) |> int
                let cmsgLevel = BitConverter.ToInt32(cmsgBuf, offset + 8)
                let cmsgType = BitConverter.ToInt32(cmsgBuf, offset + 12)

                if cmsgLevel = Unix.SOL_SOCKET && cmsgType = Unix.SCM_RIGHTS && cmsgLen > 16 then
                    let dataLen = cmsgLen - Unix.CMSG_DATA_OFFSET
                    let numFds = dataLen / 4
                    for i in 0 .. numFds - 1 do
                        let fdVal = BitConverter.ToInt32(cmsgBuf, offset + Unix.CMSG_DATA_OFFSET + i * 4)
                        fds <- fdVal :: fds

                offset <- offset + Unix.CMSG_ALIGN(cmsgLen)
            List.rev fds

    /// Send a message (no fd passing)
    member this.Send(buf: byte[], len: int) =
        this.SendWithFds(buf, len, [])

    /// Send in wire order, retaining ancillary descriptors only on the first write.
    member _.SendWithFds(buf: byte[], len: int, fds: int list) =
        let slot = SendSlot(buf, len, fds)
        try
            while slot.Remaining > 0un do
                let written = Unix.sendmsg(fd, slot.MsghdrAddr, 0x4000)
                if written > 0n then slot.Advance(written)
                elif written = 0n then failwith "Wayland sendmsg made no progress"
                else
                    let errno = Marshal.GetLastWin32Error()
                    if errno <> 4 then failwithf "Wayland sendmsg failed: errno %d" errno
        finally slot.Release()

    /// Encode a request into a fresh buffer and send it (optionally with fds)
    member this.SendRequest(encodeFn: byte[] -> int, ?fds: int list) =
        let buf = Array.zeroCreate<byte> 4096
        let len = encodeFn buf
        this.SendWithFds(buf, len, defaultArg fds [])

    /// Get the socket fd (for external use)
    member _.Fd = fd

    /// Whether the client is connected
    member _.Connected = connected

    /// Cleanup
    member _.Dispose() =
        if fd >= 0 then
            Unix.close(fd) |> ignore
            fd <- -1
        connected <- false
        if recvPin.IsAllocated then recvPin.Free()
        if recvIovPin.IsAllocated then recvIovPin.Free()
        if recvMsgPin.IsAllocated then recvMsgPin.Free()
        if cmsgPin.IsAllocated then cmsgPin.Free()
        while pendingFds.Count > 0 do Unix.close(pendingFds.Dequeue()) |> ignore

    interface IDisposable with
        member this.Dispose() = this.Dispose()
