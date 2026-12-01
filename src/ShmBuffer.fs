/// Shared memory buffer management for Wayland SHM
module Rbt.Platform.ShmBuffer

open System
open System.Runtime.InteropServices
open Microsoft.FSharp.NativeInterop
open Rbt.Renderer

#nowarn "9"

module private Native =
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

    // memfd_create syscall number on x86_64
    let SYS_MEMFD_CREATE = 319n

    [<Literal>]
    let PROT_READ = 0x1
    [<Literal>]
    let PROT_WRITE = 0x2
    [<Literal>]
    let MAP_SHARED = 0x01

    let memfd_create (name: string) =
        let nameBytes = System.Text.Encoding.UTF8.GetBytes(name + "\x00")
        let namePin = GCHandle.Alloc(nameBytes, GCHandleType.Pinned)
        try
            memfd_create_syscall(SYS_MEMFD_CREATE, namePin.AddrOfPinnedObject(), 0u)
        finally
            namePin.Free()

/// A single SHM buffer backed by a memfd
type ShmBufferSlot = {
    Fd: int
    Ptr: nativeint
    Size: int
    Width: int
    Height: int
    Stride: int
    mutable InUse: bool  // Set true when attached, cleared on wl_buffer.release
}

/// Double-buffered SHM pool for Wayland rendering
type ShmPool(width: int, height: int) =
    let stride = width * 4  // BGRA8888
    let bufSize = stride * height
    let poolSize = bufSize * 2  // Two buffers

    // Create memfd
    let fd = Native.memfd_create("wl-shm")
    do if fd < 0 then failwithf "memfd_create failed: errno %d" (Marshal.GetLastWin32Error())

    // Size the fd
    do
        let ret = Native.ftruncate(fd, int64 poolSize)
        if ret < 0 then failwithf "ftruncate failed: errno %d" (Marshal.GetLastWin32Error())

    // mmap the whole pool
    let poolPtr = Native.mmap(0n, unativeint poolSize, Native.PROT_READ ||| Native.PROT_WRITE, Native.MAP_SHARED, fd, 0L)
    do if poolPtr = -1n then failwith "mmap failed for SHM pool"

    let buffers = [|
        { Fd = fd; Ptr = poolPtr; Size = bufSize; Width = width; Height = height; Stride = stride; InUse = false }
        { Fd = fd; Ptr = poolPtr + nativeint bufSize; Size = bufSize; Width = width; Height = height; Stride = stride; InUse = false }
    |]

    let mutable disposed = false

    /// Get the memfd for creating wl_shm_pool
    member _.Fd = fd
    member _.PoolSize = poolSize
    member _.Width = width
    member _.Height = height
    member _.Stride = stride

    /// Get the next available buffer (double-buffering)
    member _.GetBuffer() : ShmBufferSlot option =
        buffers |> Array.tryFind (fun b -> not b.InUse)

    /// Release a buffer (called when wl_buffer.release event arrives)
    member _.ReleaseBuffer(index: int) =
        if index >= 0 && index < buffers.Length then
            buffers.[index].InUse <- false

    /// Get buffer index by its offset in the pool
    member _.BufferIndexByOffset(offset: int) =
        if offset = 0 then 0
        elif offset = bufSize then 1
        else -1

    /// Get buffer offset in the pool
    member _.BufferOffset(index: int) = index * bufSize

    /// Get the slot index (0 or 1) for a given slot
    member _.SlotIndex(slot: ShmBufferSlot) : int =
        if slot.Ptr = poolPtr then 0
        elif slot.Ptr = poolPtr + nativeint bufSize then 1
        else failwith "Unknown buffer slot"

    /// Copy a Rbt.Renderer.Framebuffer into a SHM buffer slot
    /// Renderer uses RGBA Color[] premultiplied; Wayland SHM expects BGRA8888 premultiplied
    member _.CopyFramebuffer(slot: ShmBufferSlot, fb: Framebuffer) =
        // Framebuffer is packed BGRA uint32 matching Wayland ARGB8888 byte order.
        // Pin the Memory<uint32> and memcpy to the mmap'd SHM region.
        use pin = fb.Px.Pin()
        let src = nativeint (NativePtr.toNativeInt (NativePtr.ofVoidPtr<byte> (pin.Pointer)))
        let rowBytes = width * 4
        if fb.W = width && stride = rowBytes then
            // Single memcpy for matching layout
            let copyBytes = min (fb.H * rowBytes) (height * stride)
            Buffer.MemoryCopy(NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> src),
                              NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> slot.Ptr),
                              int64 (height * stride), int64 copyBytes)
        else
            let copyW = min width fb.W
            for y = 0 to min (height - 1) (fb.H - 1) do
                let srcOff = nativeint (y * fb.W * 4)
                let dstOff = nativeint (y * stride)
                Buffer.MemoryCopy(NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> (src + srcOff)),
                                  NativePtr.toVoidPtr (NativePtr.ofNativeInt<byte> (slot.Ptr + dstOff)),
                                  int64 (copyW * 4), int64 (copyW * 4))

    /// Dispose
    member _.Dispose() =
        if not disposed then
            disposed <- true
            Native.munmap(poolPtr, unativeint poolSize) |> ignore
            Native.close(fd) |> ignore

    interface IDisposable with
        member this.Dispose() = this.Dispose()
