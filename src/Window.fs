namespace Rbt.Platform

open System.Runtime.InteropServices
open Rbt.Renderer

/// Native helpers shared across window backends
module internal WindowNative =
    [<DllImport("libc", SetLastError = true)>]
    extern int eventfd(uint32 initval, int flags)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint read(int fd, nativeint buf, unativeint count)

    [<DllImport("libc", SetLastError = true)>]
    extern nativeint write(int fd, nativeint buf, unativeint count)

    let [<Literal>] EFD_NONBLOCK = 0x800
    let [<Literal>] EFD_CLOEXEC = 0x80000

    /// Create an eventfd for waking the event loop
    let createWakeFd () =
        eventfd(0u, EFD_NONBLOCK ||| EFD_CLOEXEC)

    /// Write to eventfd to wake poll
    let wake (fd: int) =
        let buf = Array.zeroCreate<byte> 8
        buf.[0] <- 1uy
        let pin = GCHandle.Alloc(buf, GCHandleType.Pinned)
        try write(fd, pin.AddrOfPinnedObject(), 8un) |> ignore
        finally pin.Free()

    /// Drain eventfd (read the counter)
    let drain (fd: int) =
        let buf = Array.zeroCreate<byte> 8
        let pin = GCHandle.Alloc(buf, GCHandleType.Pinned)
        try read(fd, pin.AddrOfPinnedObject(), 8un) |> ignore
        finally pin.Free()

/// Input events from the windowing system
type InputEvent =
    | MouseMove of x: float * y: float
    | MouseButton of button: int * pressed: bool * x: float * y: float
    | MouseScroll of dx: float * dy: float
    | KeyDown of keycode: int * keysym: uint32
    | KeyUp of keycode: int * keysym: uint32
    | MouseLeave
    /// Keyboard focus entered (true) or left (false) the window.
    | FocusChange of focused: bool
    /// Authoritative modifier state from wl_keyboard.modifiers (via xkb). Replaces per-key
    /// press/release tracking, so a release missed during focus loss can't latch a modifier.
    | ModifiersChanged of shift: bool * ctrl: bool * alt: bool
    | Resize of width: int * height: int
    | Close

/// Abstract window interface for display backends
type IWindow =
    /// Run the event loop. onInput is called for each input event.
    /// onRender is called when a frame is needed, given (width, height) -> Cmd list.
    abstract Run: onInput:(InputEvent -> unit) * onRender:(int -> int -> Cmd list) -> unit
    /// Request a redraw on the next frame
    abstract RequestRedraw: unit -> unit
    /// Schedule a one-shot timer callback after delayMs milliseconds. Returns a timer ID.
    abstract SetTimeout: delayMs: int * callback: (unit -> unit) -> int
    /// Cancel a pending timeout by its ID
    abstract ClearTimeout: id: int -> unit
    /// Close the window
    abstract Close: unit -> unit
    /// Set the mouse cursor shape by freedesktop name (e.g. "default", "text", "pointer", "grab")
    abstract SetCursor: name: string -> unit
    /// Whether the compositor provides server-side window decorations (title bar, buttons).
    abstract HasServerDecorations: bool
    /// Initiate an interactive (compositor-driven) window move.
    abstract InteractiveMove: unit -> unit
    /// Minimize the window.
    abstract SetMinimized: unit -> unit
    /// Toggle between maximized and restored state.
    abstract ToggleMaximize: unit -> unit
    /// Update the window title at runtime.
    abstract SetTitle: string -> unit
