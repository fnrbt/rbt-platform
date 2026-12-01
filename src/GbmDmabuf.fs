/// Zero-copy GL presentation support: GBM-allocated dmabuf render targets wrapped as
/// EGLImages/FBOs, plus the minimal zwp_linux_dmabuf_v1 wire encoders.
///
/// This is the GPU side of the VIDTERM_GL_DIRECT path. The GL renderer draws into a
/// persistent FBO (color texture + stencil) on the EGL context created here, then the
/// window Y-flip-blits that FBO into a dmabuf-backed FBO. The dmabuf is handed to the
/// compositor as a wl_buffer, avoiding the glReadPixels + software-raster-into-SHM copy.
module Rbt.Platform.GbmDmabuf

open System
open System.Runtime.InteropServices
open Rbt.Renderer

#nowarn "9"

// ============================================================================
// libc (render node open/close)
// ============================================================================

module private Libc =
    [<DllImport("libc", SetLastError = true)>]
    extern int ``open``(string path, int flags)
    [<DllImport("libc", SetLastError = true)>]
    extern int close(int fd)
    [<Literal>]
    let O_RDWR = 0x2
    [<Literal>]
    let O_CLOEXEC = 0x80000

// ============================================================================
// GBM bindings (subset copied for reference from composit/src/Gbm.fs)
// ============================================================================

module private Gbm =
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_create_device")>]
    extern nativeint gbm_create_device(int fd)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_device_destroy")>]
    extern void gbm_device_destroy(nativeint gbm)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_create")>]
    extern nativeint gbm_bo_create(nativeint gbm, uint32 width, uint32 height, uint32 format, uint32 flags)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_create_with_modifiers2")>]
    extern nativeint gbm_bo_create_with_modifiers2(nativeint gbm, uint32 width, uint32 height, uint32 format, uint64[] modifiers, uint32 count, uint32 flags)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_destroy")>]
    extern void gbm_bo_destroy(nativeint bo)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_get_fd")>]
    extern int gbm_bo_get_fd(nativeint bo)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_get_stride")>]
    extern uint32 gbm_bo_get_stride(nativeint bo)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_get_offset")>]
    extern uint32 gbm_bo_get_offset(nativeint bo, int plane)
    [<DllImport("libgbm.so.1", EntryPoint = "gbm_bo_get_modifier")>]
    extern uint64 gbm_bo_get_modifier(nativeint bo)

    // GBM usage flags
    let GBM_BO_USE_RENDERING = 0x4u
    let GBM_BO_USE_LINEAR = 0x10u

// ============================================================================
// Constants
// ============================================================================

/// DRM_FORMAT_XRGB8888 ('XR24', little-endian). Opaque 32-bit: no alpha surprises.
let DRM_FORMAT_XRGB8888 = 0x34325258u
/// DRM_FORMAT_MOD_LINEAR — simple row-major layout, always importable.
let DRM_FORMAT_MOD_LINEAR = 0UL

// EGL platform / image / dma_buf import enums (EGL_KHR_platform_gbm,
// EGL_KHR_image_base, EGL_EXT_image_dma_buf_import[_modifiers]).
let private EGL_PLATFORM_GBM_KHR = 0x31D7
let private EGL_LINUX_DMA_BUF_EXT = 0x3270
let private EGL_LINUX_DRM_FOURCC_EXT = 0x3271
let private EGL_DMA_BUF_PLANE0_FD_EXT = 0x3272
let private EGL_DMA_BUF_PLANE0_OFFSET_EXT = 0x3273
let private EGL_DMA_BUF_PLANE0_PITCH_EXT = 0x3274
let private EGL_DMA_BUF_PLANE0_MODIFIER_LO_EXT = 0x3443
let private EGL_DMA_BUF_PLANE0_MODIFIER_HI_EXT = 0x3444
let private EGL_NONE_ = 0x3038
let private EGL_WIDTH_ = 0x3057
let private EGL_HEIGHT_ = 0x3056

// ============================================================================
// EGL client-extension entrypoints (not in the .so export table; loaded via
// eglGetProcAddress and marshalled as delegates)
// ============================================================================

[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type private EglGetPlatformDisplayEXT = delegate of uint32 * nativeint * nativeint -> nativeint
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type private EglCreateImageKHR = delegate of nativeint * nativeint * uint32 * nativeint * int[] -> nativeint
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type private EglDestroyImageKHR = delegate of nativeint * nativeint -> uint32
[<UnmanagedFunctionPointer(CallingConvention.Cdecl)>]
type private GlEGLImageTargetTexture2DOES = delegate of uint32 * nativeint -> unit

let mutable private pGetPlatformDisplay : EglGetPlatformDisplayEXT = null
let mutable private pCreateImage : EglCreateImageKHR = null
let mutable private pDestroyImage : EglDestroyImageKHR = null
let mutable private pImageTargetTexture : GlEGLImageTargetTexture2DOES = null

let private loadProc<'T> (name: string) : 'T =
    let ptr = Egl.eglGetProcAddress name
    if ptr = 0n then Unchecked.defaultof<'T>
    else Marshal.GetDelegateForFunctionPointer<'T>(ptr)

let private loadEntrypoints () : bool =
    if isNull (box pGetPlatformDisplay) then
        pGetPlatformDisplay <- loadProc<EglGetPlatformDisplayEXT> "eglGetPlatformDisplayEXT"
    if isNull (box pCreateImage) then
        pCreateImage <- loadProc<EglCreateImageKHR> "eglCreateImageKHR"
    if isNull (box pDestroyImage) then
        pDestroyImage <- loadProc<EglDestroyImageKHR> "eglDestroyImageKHR"
    if isNull (box pImageTargetTexture) then
        pImageTargetTexture <- loadProc<GlEGLImageTargetTexture2DOES> "glEGLImageTargetTexture2DOES"
    not (isNull (box pCreateImage) || isNull (box pDestroyImage) || isNull (box pImageTargetTexture))

// ============================================================================
// dmabuf-backed render target
// ============================================================================

/// One GBM buffer object plus its EGLImage / GL texture / FBO and the wl_buffer we
/// registered for it. The gbm_bo must outlive the wl_buffer.
type DmabufBo =
    { Bo: nativeint
      Stride: uint32
      Offset: uint32
      ModifierHi: uint32
      ModifierLo: uint32
      Image: nativeint
      Texture: int
      Fbo: int
      /// dmabuf fd, or -1 once handed to the compositor (create_immed dups it).
      mutable Fd: int
      /// wl_buffer object id (assigned by the window once created).
      mutable WlBufferId: uint32
      /// True from attach until wl_buffer.release.
      mutable Busy: bool }

/// EGL context (surfaceless) + GBM device used for the GL-direct path.
type GlDirectContext =
    { DrmFd: int
      Gbm: nativeint
      Egl: Egl.EglContext }

/// Open the render node, create a GBM device, and create a surfaceless GLES2 EGL
/// context on the GBM platform display. Returns None (with a one-line stderr log)
/// if any step fails, so the caller can fall back to SHM.
let tryInitContext () : GlDirectContext option =
    let fail (msg: string) = eprintfn "[gldirect] init failed: %s" msg; None
    if not (loadEntrypoints ()) then fail "EGL dma_buf import entrypoints unavailable"
    else
    let fd = Libc.``open`` ("/dev/dri/renderD128", Libc.O_RDWR ||| Libc.O_CLOEXEC)
    if fd < 0 then fail (sprintf "open /dev/dri/renderD128 errno %d" (Marshal.GetLastWin32Error()))
    else
    let gbm = Gbm.gbm_create_device fd
    if gbm = 0n then (Libc.close fd |> ignore; fail "gbm_create_device")
    else
    // EGL display on the GBM platform (renders to the same GPU that owns the bos).
    let dpy =
        if isNull (box pGetPlatformDisplay) then Egl.eglGetDisplay gbm
        else pGetPlatformDisplay.Invoke(uint32 EGL_PLATFORM_GBM_KHR, gbm, 0n)
    if dpy = 0n then (Gbm.gbm_device_destroy gbm; Libc.close fd |> ignore; fail "eglGetPlatformDisplay(GBM)")
    else
    let mutable major, minor = 0, 0
    if not (Egl.eglInitialize(dpy, &major, &minor)) then
        Gbm.gbm_device_destroy gbm; Libc.close fd |> ignore
        fail (sprintf "eglInitialize error 0x%X" (Egl.eglGetError()))
    else
    // We render surfaceless into FBOs (the persistent backend owns an RGBA8 color texture
    // + stencil renderbuffer), so the config only needs to be an ES2-renderable RGB config.
    // GBM-platform configs advertise EGL_WINDOW_BIT (for gbm surfaces), not PBUFFER_BIT, and
    // may carry no alpha/stencil — over-constraining those yields zero configs.
    let EGL_WINDOW_BIT = 0x0004
    let configAttribs =
        [| Egl.EGL_SURFACE_TYPE; EGL_WINDOW_BIT
           Egl.EGL_RENDERABLE_TYPE; Egl.EGL_OPENGL_ES2_BIT
           Egl.EGL_RED_SIZE; 8; Egl.EGL_GREEN_SIZE; 8; Egl.EGL_BLUE_SIZE; 8
           Egl.EGL_NONE |]
    let configs = Array.zeroCreate<nativeint> 1
    let mutable numConfig = 0
    if not (Egl.eglChooseConfig(dpy, configAttribs, configs, 1, &numConfig)) || numConfig = 0 then
        Egl.eglTerminate dpy |> ignore; Gbm.gbm_device_destroy gbm; Libc.close fd |> ignore
        fail (sprintf "eglChooseConfig error 0x%X" (Egl.eglGetError()))
    else
    Egl.eglBindAPI(Egl.EGL_OPENGL_ES_API) |> ignore
    let ctxAttribs = [| Egl.EGL_CONTEXT_CLIENT_VERSION; 2; Egl.EGL_NONE |]
    let ctx = Egl.eglCreateContext(dpy, configs.[0], Egl.EGL_NO_CONTEXT, ctxAttribs)
    if ctx = Egl.EGL_NO_CONTEXT then
        Egl.eglTerminate dpy |> ignore; Gbm.gbm_device_destroy gbm; Libc.close fd |> ignore
        fail (sprintf "eglCreateContext error 0x%X" (Egl.eglGetError()))
    else
    // Surfaceless: we only ever render into FBOs (EGL_KHR_surfaceless_context).
    if not (Egl.eglMakeCurrent(dpy, Egl.EGL_NO_SURFACE, Egl.EGL_NO_SURFACE, ctx)) then
        Egl.eglDestroyContext(dpy, ctx) |> ignore; Egl.eglTerminate dpy |> ignore
        Gbm.gbm_device_destroy gbm; Libc.close fd |> ignore
        fail (sprintf "eglMakeCurrent surfaceless error 0x%X (no EGL_KHR_surfaceless_context?)" (Egl.eglGetError()))
    else
        eprintfn "[gldirect] render node opened (fd=%d), gbm device + surfaceless EGL %d.%d ctx ready" fd major minor
        Some { DrmFd = fd; Gbm = gbm; Egl = { Egl.Display = dpy; Egl.Surface = Egl.EGL_NO_SURFACE; Egl.Context = ctx } }

/// Allocate one dmabuf render target of the given size, import it as an EGLImage,
/// and build a GL texture + FBO around it. Assumes the EGL context is current.
let tryAllocBo (ctx: GlDirectContext) (w: int) (h: int) : DmabufBo option =
    let gbm = ctx.Gbm
    // Prefer explicit LINEAR modifier; fall back to the plain USE_LINEAR path.
    let modifiers = [| DRM_FORMAT_MOD_LINEAR |]
    let bo =
        let b = Gbm.gbm_bo_create_with_modifiers2(gbm, uint32 w, uint32 h, DRM_FORMAT_XRGB8888, modifiers, 1u, Gbm.GBM_BO_USE_RENDERING)
        if b <> 0n then b
        else Gbm.gbm_bo_create(gbm, uint32 w, uint32 h, DRM_FORMAT_XRGB8888, Gbm.GBM_BO_USE_RENDERING ||| Gbm.GBM_BO_USE_LINEAR)
    if bo = 0n then (eprintfn "[gldirect] gbm_bo_create failed for %dx%d" w h; None)
    else
    let fd = Gbm.gbm_bo_get_fd bo
    if fd < 0 then (Gbm.gbm_bo_destroy bo; eprintfn "[gldirect] gbm_bo_get_fd failed"; None)
    else
    let stride = Gbm.gbm_bo_get_stride bo
    let offset = Gbm.gbm_bo_get_offset(bo, 0)
    let modifier =
        let m = Gbm.gbm_bo_get_modifier bo
        // DRM_FORMAT_MOD_INVALID (all-ones) means "unknown" — treat as LINEAR for import.
        if m = 0xFFFFFFFFFFFFFFFFUL then DRM_FORMAT_MOD_LINEAR else m
    let modHi = uint32 (modifier >>> 32)
    let modLo = uint32 (modifier &&& 0xFFFFFFFFUL)
    // Import the dmabuf as an EGLImage (explicit LINEAR modifier).
    let attribs =
        [| EGL_WIDTH_; w
           EGL_HEIGHT_; h
           EGL_LINUX_DRM_FOURCC_EXT; int DRM_FORMAT_XRGB8888
           EGL_DMA_BUF_PLANE0_FD_EXT; fd
           EGL_DMA_BUF_PLANE0_OFFSET_EXT; int offset
           EGL_DMA_BUF_PLANE0_PITCH_EXT; int stride
           EGL_DMA_BUF_PLANE0_MODIFIER_LO_EXT; int modLo
           EGL_DMA_BUF_PLANE0_MODIFIER_HI_EXT; int modHi
           EGL_NONE_ |]
    let image = pCreateImage.Invoke(ctx.Egl.Display, Egl.EGL_NO_CONTEXT, uint32 EGL_LINUX_DMA_BUF_EXT, 0n, attribs)
    if image = 0n then
        Libc.close fd |> ignore; Gbm.gbm_bo_destroy bo
        eprintfn "[gldirect] eglCreateImageKHR failed (error 0x%X)" (Egl.eglGetError()); None
    else
    // Bind the EGLImage to a plain GL_TEXTURE_2D so it is color-renderable as an FBO
    // attachment (EXTERNAL_OES is sample-only and cannot be an FBO target).
    let mutable tex = 0
    Gl.glGenTextures(1, &tex)
    Gl.glBindTexture(Gl.GL_TEXTURE_2D, tex)
    pImageTargetTexture.Invoke(uint32 Gl.GL_TEXTURE_2D, image)
    Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MIN_FILTER, Gl.GL_NEAREST)
    Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_MAG_FILTER, Gl.GL_NEAREST)
    Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_S, Gl.GL_CLAMP_TO_EDGE)
    Gl.glTexParameteri(Gl.GL_TEXTURE_2D, Gl.GL_TEXTURE_WRAP_T, Gl.GL_CLAMP_TO_EDGE)
    let mutable fbo = 0
    Gl.glGenFramebuffers(1, &fbo)
    Gl.glBindFramebuffer(Gl.GL_FRAMEBUFFER, fbo)
    Gl.glFramebufferTexture2D(Gl.GL_FRAMEBUFFER, Gl.GL_COLOR_ATTACHMENT0, Gl.GL_TEXTURE_2D, tex, 0)
    let status = Gl.glCheckFramebufferStatus(Gl.GL_FRAMEBUFFER)
    Gl.glBindTexture(Gl.GL_TEXTURE_2D, 0)
    Gl.glBindFramebuffer(Gl.GL_FRAMEBUFFER, 0)
    if status <> Gl.GL_FRAMEBUFFER_COMPLETE then
        let mutable f = fbo
        let mutable t = tex
        Gl.glDeleteFramebuffers(1, &f); Gl.glDeleteTextures(1, &t)
        pDestroyImage.Invoke(ctx.Egl.Display, image) |> ignore
        Libc.close fd |> ignore; Gbm.gbm_bo_destroy bo
        eprintfn "[gldirect] dmabuf FBO incomplete: 0x%X" status; None
    else
        Some { Bo = bo; Stride = stride; Offset = offset; ModifierHi = modHi; ModifierLo = modLo
               Image = image; Texture = tex; Fbo = fbo; Fd = fd; WlBufferId = 0u; Busy = false }

/// Tear down one dmabuf target. Call with the EGL context current.
let destroyBo (ctx: GlDirectContext) (bo: DmabufBo) =
    let mutable f = bo.Fbo
    let mutable t = bo.Texture
    if bo.Fbo <> 0 then Gl.glDeleteFramebuffers(1, &f)
    if bo.Texture <> 0 then Gl.glDeleteTextures(1, &t)
    if bo.Image <> 0n && not (isNull (box pDestroyImage)) then pDestroyImage.Invoke(ctx.Egl.Display, bo.Image) |> ignore
    if bo.Fd >= 0 then Libc.close bo.Fd |> ignore; bo.Fd <- -1
    if bo.Bo <> 0n then Gbm.gbm_bo_destroy bo.Bo

/// Tear down the EGL context and GBM device. Call after all bos are destroyed.
let teardown (ctx: GlDirectContext) =
    Egl.eglMakeCurrent(ctx.Egl.Display, Egl.EGL_NO_SURFACE, Egl.EGL_NO_SURFACE, Egl.EGL_NO_CONTEXT) |> ignore
    Egl.eglDestroyContext(ctx.Egl.Display, ctx.Egl.Context) |> ignore
    Egl.eglTerminate ctx.Egl.Display |> ignore
    if ctx.Gbm <> 0n then Gbm.gbm_device_destroy ctx.Gbm
    if ctx.DrmFd >= 0 then Libc.close ctx.DrmFd |> ignore

// ============================================================================
// zwp_linux_dmabuf_v1 / zwp_linux_buffer_params_v1 wire encoders
//
// Hand-written to match the generated encoder style; fd arguments occupy zero bytes
// in the message body (they travel via SCM_RIGHTS ancillary data).
// ============================================================================

module Proto =
    open System.Buffers.Binary

    let private wU32 (buf: byte[]) off (v: uint32) =
        BinaryPrimitives.WriteUInt32LittleEndian(Span<byte>(buf, off, 4), v)
    let private wI32 (buf: byte[]) off (v: int) =
        BinaryPrimitives.WriteInt32LittleEndian(Span<byte>(buf, off, 4), v)
    let private header (buf: byte[]) (objId: uint32) (size: int) (opcode: int) =
        wU32 buf 0 objId
        wU32 buf 4 ((uint32 size <<< 16) ||| uint32 opcode)

    /// zwp_linux_dmabuf_v1.create_params (opcode 1): new_id params
    let createParams (buf: byte[]) (dmabufId: uint32) (paramsId: uint32) : int =
        header buf dmabufId 12 1
        wU32 buf 8 paramsId
        12

    /// zwp_linux_buffer_params_v1.add (opcode 1): fd(ancillary), plane_idx, offset, stride, mod_hi, mod_lo
    let add (buf: byte[]) (paramsId: uint32) (planeIdx: uint32) (offset: uint32) (stride: uint32) (modHi: uint32) (modLo: uint32) : int =
        header buf paramsId 28 1
        wU32 buf 8 planeIdx
        wU32 buf 12 offset
        wU32 buf 16 stride
        wU32 buf 20 modHi
        wU32 buf 24 modLo
        28

    /// zwp_linux_buffer_params_v1.create_immed (opcode 3): new_id buffer, width, height, format, flags
    let createImmed (buf: byte[]) (paramsId: uint32) (bufferId: uint32) (width: int) (height: int) (format: uint32) (flags: uint32) : int =
        header buf paramsId 28 3
        wU32 buf 8 bufferId
        wI32 buf 12 width
        wI32 buf 16 height
        wU32 buf 20 format
        wU32 buf 24 flags
        28

    /// zwp_linux_buffer_params_v1.destroy (opcode 0)
    let destroyParams (buf: byte[]) (paramsId: uint32) : int =
        header buf paramsId 8 0
        8
