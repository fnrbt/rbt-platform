/// Persistent Zig decoder worker with memfd pool and Unix socketpair.
/// Communication: 16-byte request + path → 8-byte response (+ optional error).
/// Decoded BGRA premultiplied pixels are written directly into shared memory slots.
module Rbt.Platform.ImageDecode

open System
open System.Collections.Concurrent
open System.Runtime.InteropServices
open System.Threading
open Microsoft.FSharp.NativeInterop
open Rbt.Renderer

#nowarn "9"

// ============================================================================
// Constants
// ============================================================================

let [<Literal>] NUM_SLOTS = 8
let [<Literal>] SLOT_SIZE = 16 * 1024 * 1024   // 16 MB per slot (fits 2048x2048 BGRA)

// ============================================================================
// Native imports
// ============================================================================

module Native =
    let SYS_MEMFD_CREATE = 319n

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
    extern int socketpair(int domain, int typ, int protocol, int[] sv)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint read(int fd, nativeint buf, unativeint count)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint write(int fd, nativeint buf, unativeint count)

    // posix_spawn
    [<DllImport("libc")>]
    extern int posix_spawn_file_actions_init(nativeint fa)

    [<DllImport("libc")>]
    extern int posix_spawn_file_actions_destroy(nativeint fa)

    [<DllImport("libc")>]
    extern int posix_spawn_file_actions_addclose(nativeint fa, int fd)

    [<DllImport("libc")>]
    extern int posix_spawn(int& pid, nativeint path, nativeint fa, nativeint attrp, nativeint argv, nativeint envp)

    [<DllImport("libc", SetLastError = true)>]
    extern int eventfd(uint32 initval, int flags)

    [<Literal>]
    let EFD_NONBLOCK = 0x800
    [<Literal>]
    let EFD_CLOEXEC = 0x80000

    [<Literal>]
    let AF_UNIX = 1
    [<Literal>]
    let SOCK_STREAM = 1
    [<Literal>]
    let PROT_READ = 0x1
    [<Literal>]
    let PROT_WRITE = 0x2
    [<Literal>]
    let MAP_SHARED = 0x01

    let memfd_create (name: string) =
        let nameBytes = Text.Encoding.UTF8.GetBytes(name + "\x00")
        let namePin = GCHandle.Alloc(nameBytes, GCHandleType.Pinned)
        try
            memfd_create_syscall(SYS_MEMFD_CREATE, namePin.AddrOfPinnedObject(), 0u)
        finally
            namePin.Free()

    /// Read exactly `count` bytes from fd.
    let readExact (fd: int) (ptr: nativeint) (count: int) =
        let mutable off = 0
        while off < count do
            let n = int (read(fd, ptr + nativeint off, unativeint (count - off)))
            if n <= 0 then failwith "read: connection closed"
            off <- off + n

    /// Write all bytes to fd.
    let writeAll (fd: int) (ptr: nativeint) (count: int) =
        let mutable off = 0
        while off < count do
            let n = int (write(fd, ptr + nativeint off, unativeint (count - off)))
            if n <= 0 then failwith "write: connection closed"
            off <- off + n

    /// Allocate a null-terminated array of null-terminated C strings.
    /// Returns (pinned GCHandle for the pointer array, native string pointers to free).
    let allocCStringArray (strs: string[]) : GCHandle * nativeint[] =
        let ptrs = Array.zeroCreate<nativeint> (strs.Length + 1)
        for i in 0 .. strs.Length - 1 do
            ptrs.[i] <- Marshal.StringToHGlobalAnsi(strs.[i])
        // ptrs.[strs.Length] = 0n (NULL terminator) — already zero
        let pin = GCHandle.Alloc(ptrs, GCHandleType.Pinned)
        (pin, ptrs)

    let freeCStringArray (pin: GCHandle) (ptrs: nativeint[]) =
        if pin.IsAllocated then pin.Free()
        for p in ptrs do
            if p <> 0n then Marshal.FreeHGlobal(p)

    /// Build envp from current process environment.
    let allocEnvp () : GCHandle * nativeint[] =
        let vars = Environment.GetEnvironmentVariables()
        let entries = ResizeArray<string>()
        for entry in vars do
            let de = entry :?> Collections.DictionaryEntry
            entries.Add(sprintf "%O=%O" de.Key de.Value)
        allocCStringArray (entries.ToArray())

    /// Spawn a process via posix_spawn. Closes `closeFd` in the child.
    let spawnProcess (exePath: string) (args: string[]) (closeFd: int) : int =
        // Allocate posix_spawn_file_actions_t (128 bytes covers glibc + musl)
        let faPtr = Marshal.AllocHGlobal(128)
        NativePtr.initBlock (NativePtr.ofNativeInt<byte> faPtr) 0uy 128u
        posix_spawn_file_actions_init(faPtr) |> ignore
        posix_spawn_file_actions_addclose(faPtr, closeFd) |> ignore

        let pathPtr = Marshal.StringToHGlobalAnsi(exePath)
        let (argvPin, argvPtrs) = allocCStringArray args
        let (envpPin, envpPtrs) = allocEnvp ()
        try
            let mutable pid = 0
            let ret = posix_spawn(&pid, pathPtr, faPtr, 0n, argvPin.AddrOfPinnedObject(), envpPin.AddrOfPinnedObject())
            if ret <> 0 then failwithf "posix_spawn failed: %d" ret
            pid
        finally
            posix_spawn_file_actions_destroy(faPtr) |> ignore
            Marshal.FreeHGlobal(faPtr)
            Marshal.FreeHGlobal(pathPtr)
            freeCStringArray argvPin argvPtrs
            freeCStringArray envpPin envpPtrs

// ============================================================================
// Protocol structs (must match decoder/src/protocol.zig)
// ============================================================================

[<Struct; StructLayout(LayoutKind.Sequential, Pack = 1, Size = 16)>]
type DecodeRequest =
    val mutable Op: byte
    val mutable Fit: byte
    val mutable TargetW: uint16
    val mutable TargetH: uint16
    val mutable Flags: byte
    val mutable Slot: byte
    val mutable CropX: byte
    val mutable CropY: byte
    val mutable Reserved: uint16
    val mutable PathLen: uint32

[<Struct; StructLayout(LayoutKind.Sequential, Pack = 1, Size = 8)>]
type DecodeResponse =
    val mutable Status: byte
    val mutable Slot: byte
    val mutable Width: uint16
    val mutable Height: uint16
    val mutable ErrLen: uint16

// ============================================================================
// Decoded image result
// ============================================================================

type DecodedImage = {
    Fb: Framebuffer
    Slot: int
}

// ============================================================================
// Module state
// ============================================================================

let mutable private sockFd = -1
let mutable private poolPtr = 0n
let mutable private poolFd = -1
let mutable private workerPid = 0
let private slotInUse = Array.create NUM_SLOTS false
let private slotAge = Array.create NUM_SLOTS 0L   // timestamp for LRU eviction
let mutable private ageCounter = 0L
let private slotLock = obj()
let private pending = ConcurrentDictionary<int, string>()          // slot → url
let private cache = ConcurrentDictionary<string, Result<DecodedImage, string>>()
let mutable private onReady: unit -> unit = ignore

// Pre-pinned buffers for socket I/O (single reader thread, single writer at a time)
let private reqBuf = Array.zeroCreate<byte> 16
let private reqPin = GCHandle.Alloc(reqBuf, GCHandleType.Pinned)
let private respBuf = Array.zeroCreate<byte> 8
let private respPin = GCHandle.Alloc(respBuf, GCHandleType.Pinned)
let private pathBuf = Array.zeroCreate<byte> 4096
let private pathPin = GCHandle.Alloc(pathBuf, GCHandleType.Pinned)
let private writeLock = obj()

// ============================================================================
// Slot management
// ============================================================================

let private allocSlot () : int =
    lock slotLock (fun () ->
        // Find a free slot
        match Array.tryFindIndex (fun inUse -> not inUse) slotInUse with
        | Some i ->
            slotInUse.[i] <- true
            ageCounter <- ageCounter + 1L
            slotAge.[i] <- ageCounter
            i
        | None ->
            // Find oldest non-pending slot to evict
            let mutable oldest = -1
            let mutable oldestAge = Int64.MaxValue
            for i in 0 .. NUM_SLOTS - 1 do
                if not (pending.ContainsKey(i)) && slotAge.[i] < oldestAge then
                    oldestAge <- slotAge.[i]
                    oldest <- i
            if oldest < 0 then
                -1  // All slots have pending decodes, cannot allocate
            else
                // Copy evicted slot's pixel data to managed memory so cache stays valid
                for kvp in cache do
                    match kvp.Value with
                    | Ok img when img.Slot = oldest ->
                        let fb = img.Fb
                        let pixelCount = fb.W * fb.H
                        let arr = Array.zeroCreate<uint32> pixelCount
                        let pin = GCHandle.Alloc(arr, GCHandleType.Pinned)
                        try
                            let src = poolPtr + nativeint oldest * nativeint SLOT_SIZE
                            Buffer.MemoryCopy(
                                NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> src),
                                NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> (pin.AddrOfPinnedObject())),
                                int64 (pixelCount * 4), int64 (pixelCount * 4))
                        finally
                            pin.Free()
                        cache.[kvp.Key] <- Ok { Fb = { W = fb.W; H = fb.H; Px = Memory(arr) }; Slot = -1 }
                    | _ -> ()
                ageCounter <- ageCounter + 1L
                slotAge.[oldest] <- ageCounter
                oldest)

let private freeSlot (slot: int) =
    lock slotLock (fun () ->
        slotInUse.[slot] <- false
        slotAge.[slot] <- 0L)

// ============================================================================
// Find decoder binary
// ============================================================================

let private findDecoder () =
    let envPath = Environment.GetEnvironmentVariable("BROWSER_DECODER_PATH")
    if not (String.IsNullOrEmpty(envPath)) && IO.File.Exists(envPath) then
        envPath
    else
        let baseDir = AppContext.BaseDirectory
        let candidates = [
            "./decoder/img-decoder"
            IO.Path.Combine(baseDir, "img-decoder")
            IO.Path.GetFullPath(IO.Path.Combine(baseDir, "..", "..", "..", "..", "decoder", "img-decoder"))
            "decoder/img-decoder"
        ]
        candidates |> List.tryFind IO.File.Exists |> Option.defaultValue "img-decoder"

// ============================================================================
// Response reader (runs on background thread)
// ============================================================================

let private readerLoop () =
    let respPtr = respPin.AddrOfPinnedObject()
    let errBuf = Array.zeroCreate<byte> 4096
    let errPin = GCHandle.Alloc(errBuf, GCHandleType.Pinned)
    try
        try
            while true do
                // Read 8-byte response header
                Native.readExact sockFd respPtr 8
                let resp = Marshal.PtrToStructure<DecodeResponse>(respPtr)
                let slot = int resp.Slot

                // Read error message if present
                let errMsg =
                    if resp.ErrLen > 0us then
                        let len = min (int resp.ErrLen) errBuf.Length
                        Native.readExact sockFd (errPin.AddrOfPinnedObject()) len
                        Text.Encoding.UTF8.GetString(errBuf, 0, len)
                    else ""

                // Look up which URL this slot belongs to.
                // Must hold slotLock so allocSlot sees consistent pending+cache state.
                lock slotLock (fun () ->
                    match pending.TryRemove(slot) with
                    | true, url ->
                        if resp.Status = 0uy then
                            let offset = nativeint slot * nativeint SLOT_SIZE
                            let fb = Framebuffer.fromNative (poolPtr + offset) (int resp.Width) (int resp.Height)
                            cache.[url] <- Ok { Fb = fb; Slot = slot }
                        else
                            slotInUse.[slot] <- false
                            slotAge.[slot] <- 0L
                            let msg = if errMsg <> "" then errMsg else "decode failed"
                            cache.[url] <- Error msg
                    | false, _ ->
                        // Orphaned response (slot was evicted?), free it
                        slotInUse.[slot] <- false
                        slotAge.[slot] <- 0L)

                // Trigger redraw
                onReady ()
        with ex ->
            eprintfn "[img-decoder] reader thread exited: %s" ex.Message
    finally
        if errPin.IsAllocated then errPin.Free()

// ============================================================================
// Public API
// ============================================================================

/// Initialize the persistent decoder worker.  Call once at startup.
/// onImageReady is called (from a background thread) when a decode completes.
let init (onImageReady: unit -> unit) =
    onReady <- onImageReady
    let decoderPath = findDecoder ()

    // Create Unix socketpair (no CLOEXEC — child must inherit)
    let sv = Array.zeroCreate<int> 2
    if Native.socketpair(Native.AF_UNIX, Native.SOCK_STREAM, 0, sv) < 0 then
        failwithf "socketpair failed: errno %d" (Marshal.GetLastWin32Error())
    let sockBrowser = sv.[0]
    let sockWorker = sv.[1]

    // Create memfd pool
    let fd = Native.memfd_create("img-pool")
    if fd < 0 then failwithf "memfd_create failed: errno %d" (Marshal.GetLastWin32Error())
    let poolSize = int64 (NUM_SLOTS * SLOT_SIZE)
    if Native.ftruncate(fd, poolSize) < 0 then
        Native.close(fd) |> ignore
        failwithf "ftruncate failed: errno %d" (Marshal.GetLastWin32Error())
    let ptr = Native.mmap(0n, unativeint poolSize, Native.PROT_READ ||| Native.PROT_WRITE, Native.MAP_SHARED, fd, 0L)
    if ptr = -1n then
        Native.close(fd) |> ignore
        failwithf "mmap failed: errno %d" (Marshal.GetLastWin32Error())
    poolPtr <- ptr
    poolFd <- fd
    sockFd <- sockBrowser

    // posix_spawn the decoder, closing parent's socket in the child
    let args = [| decoderPath; string sockWorker; string fd; string NUM_SLOTS |]
    workerPid <- Native.spawnProcess decoderPath args sockBrowser
    eprintfn "[img-decoder] spawned pid %d (%s)" workerPid decoderPath

    // Close child's socket end in parent
    Native.close(sockWorker) |> ignore

    // Start background reader thread
    let reader = Thread(readerLoop)
    reader.IsBackground <- true
    reader.Name <- "img-decoder-reader"
    reader.Start()

/// Start an async decode.  Returns immediately.
/// `fit`: 0=fill 1=contain 2=cover 3=none 4=scale_down
/// Returns true if the decode was submitted, false if no slot was available.
let requestDecode (url: string) (filePath: string) (targetW: int) (targetH: int) (fit: byte) (cropX: byte) (cropY: byte) : bool =
    if sockFd < 0 then
        cache.[url] <- Error "decoder not initialized"
        false
    else

    let slot = allocSlot ()
    if slot < 0 then
        false  // No slot available, caller should retry later
    else
    pending.[slot] <- url

    lock writeLock (fun () ->
        let reqPtr = reqPin.AddrOfPinnedObject()
        let mutable req = DecodeRequest()
        req.Op <- 1uy  // DECODE
        req.Fit <- fit
        req.TargetW <- uint16 targetW
        req.TargetH <- uint16 targetH
        req.Flags <- 0uy
        req.Slot <- byte slot
        req.CropX <- cropX
        req.CropY <- cropY
        req.Reserved <- 0us

        let pathBytes = Text.Encoding.UTF8.GetBytes(filePath)
        let pathLen = min pathBytes.Length (pathBuf.Length - 1)
        req.PathLen <- uint32 pathLen

        Marshal.StructureToPtr(req, reqPtr, false)
        Buffer.BlockCopy(pathBytes, 0, pathBuf, 0, pathLen)

        // Write request header + path atomically (under lock)
        Native.writeAll sockFd reqPtr 16
        Native.writeAll sockFd (pathPin.AddrOfPinnedObject()) pathLen)
    true

/// Check cache for a previously decoded image.
let tryGetResult (url: string) : Result<Framebuffer, string> option =
    match cache.TryGetValue(url) with
    | true, Ok img -> Some (Ok img.Fb)
    | true, Error e -> Some (Error e)
    | false, _ -> None


/// Returns true if there are pending (in-flight) image decodes.
let hasPending () : bool =
    not pending.IsEmpty

/// Convenience: decode and return framebuffer (blocks if not cached).
/// Used by test/sim paths that don't have the async loop.
let decodeToFramebuffer (imagePath: string) : Result<Framebuffer, string> =
    match tryGetResult imagePath with
    | Some result -> result
    | None ->
        // Fallback: if worker is running, submit and poll
        if sockFd >= 0 then
            if not (requestDecode imagePath imagePath 2048 2048 4uy 50uy 50uy) then
                Error "no decoder slot available"
            else
            // Spin-wait for result (for sync callers)
            let mutable result = None
            let deadline = DateTime.UtcNow.AddSeconds(30.0)
            while result.IsNone && DateTime.UtcNow < deadline do
                Thread.Sleep(1)
                result <- tryGetResult imagePath
            result |> Option.defaultValue (Error "decode timeout")
        else
            Error "decoder not initialized"
