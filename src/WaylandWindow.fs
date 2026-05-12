/// Wayland window implementing IWindow via xdg-shell + SHM
module Platform.WaylandWindow

open System
open System.Runtime.InteropServices
open Composit.EventLoop
open Client.WlProtocol
open Renderer
open Platform.WaylandClient
open Platform.ShmBuffer

/// Wayland window state
type WaylandWindow(title: string, initialWidth: int, initialHeight: int) =
    let loop = new IoUringEventLoop(256u)
    let client = new WaylandClient(loop)

    // Protocol object IDs
    let mutable registryId = 0u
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

    // Global names from wl_registry
    let mutable compositorGlobalName = 0u
    let mutable shmGlobalName = 0u
    let mutable seatGlobalName = 0u
    let mutable xdgWmBaseGlobalName = 0u
    let mutable textInputManagerGlobalName = 0u

    // Window state
    let mutable width = initialWidth
    let mutable height = initialHeight
    let mutable configured = false
    let mutable running = false
    let mutable needsRedraw = true
    let mutable frameCallbackPending = false
    let wakeFd = WindowNative.createWakeFd()
    let mutable nextTimeoutId = 1
    let timeoutSources = System.Collections.Generic.Dictionary<int, Composit.EventLoop.EventSource>()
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

    // Callbacks
    let mutable onInput: (InputEvent -> unit) option = None
    let mutable onRender: (int -> int -> Renderer.Cmd list) option = None

    // Renderer backend
    let rasterBackend = Renderer.Raster.create()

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
            this.Send(fun arr -> let buf = Span arr in encodeWlRegistryBind buf registryId name "wl_seat" (min version 7u) seatId)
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

        // Commit to trigger configure
        this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceCommit buf wlSurfaceId)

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
        | Some pool -> pool.Dispose()
        | None -> ()

        this.CreateShmPool()

    member private this.ScheduleRedraw() =
        if not needsRedraw then
            needsRedraw <- true
            if configured && not frameCallbackPending then
                frameCallbackPending <- true
                this.RequestFrameCallback()
            WindowNative.wake wakeFd

    /// Render a frame
    member private this.RenderFrame() =
        if not configured then () else

        match shmPool, onRender with
        | Some pool, Some render ->
            needsRedraw <- false  // Clear before render so RequestRedraw() in callback works
            match pool.GetBuffer() with
            | Some slot ->
                // Get Cmd list from app
                let cmds = render width height

                // Render directly into SHM (zero-copy)
                let fb = Framebuffer.fromNative slot.Ptr width height
                rasterBackend.InitInto fb
                rasterBackend.Submit cmds
                rasterBackend.Finish() |> ignore
                slot.InUse <- true

                // Determine which wl_buffer to attach
                let slotIdx = pool.SlotIndex(slot)
                let bufferWlId = wlBufferIds.[slotIdx]

                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceAttach buf wlSurfaceId bufferWlId 0 0)
                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceDamage buf wlSurfaceId 0 0 (int32 width) (int32 height))
                this.Send(fun arr -> let buf = Span arr in encodeWlSurfaceCommit buf wlSurfaceId)

                // Request frame callback for pacing
                this.RequestFrameCallback()
                frameCallbackPending <- true

            | None ->
                // Both buffers in use, try again next frame
                ()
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

        // Create text input object if manager is available
        if textInputManagerId <> 0u && textInputId = 0u then
            textInputId <- client.AllocId()
            client.RegisterObject(textInputId, "zwp_text_input_v3")
            this.Send(fun arr -> let buf = Span arr in encodeZwpTextInputManagerV3GetTextInput buf textInputManagerId textInputId seatId)

    /// Main event dispatcher
    member private this.HandleEvent(objectId: uint32, iface: string, opcode: int, payloadData: byte[] * int * int, _fds: int list) =
        let payloadArr, payloadOffset, payloadLen = payloadData
        let payload = ReadOnlySpan<byte>(payloadArr, payloadOffset, payloadLen)
        match iface with
        | "wl_registry" ->
            match decodeWlRegistryEvent payload opcode with
            | Some (WlRegistryEvent.Global(name, ifaceName, version)) ->
                this.HandleRegistryGlobal(name, ifaceName, version)
            | Some (WlRegistryEvent.GlobalRemove _) -> ()
            | None -> ()

        | "wl_callback" ->
            match decodeWlCallbackEvent payload opcode with
            | Some (WlCallbackEvent.Done _serial) ->
                if objectId = callbackId then
                    frameCallbackPending <- false
                    // Frame callback fired - render next frame if needed
                    if needsRedraw then
                        this.RenderFrame()
            | None -> ()

        | "wl_buffer" ->
            match decodeWlBufferEvent payload opcode with
            | Some WlBufferEvent.Release ->
                // Release the buffer - mark as available
                match shmPool with
                | Some pool ->
                    if objectId = wlBufferIds.[0] then pool.ReleaseBuffer(0)
                    elif objectId = wlBufferIds.[1] then pool.ReleaseBuffer(1)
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
                    // Create SHM pool on first configure
                    this.CreateShmPool()
                elif pendingConfigure then
                    pendingConfigure <- false
                    this.RecreateShmPool()

                // Render first frame
                this.RenderFrame()
            | None -> ()

        | "xdg_toplevel" ->
            match decodeXdgToplevelEvent payload opcode with
            | Some (XdgToplevelEvent.Configure(w, h, _states)) ->
                if w > 0 && h > 0 && (w <> width || h <> height) then
                    width <- w
                    height <- h
                    pendingConfigure <- true
                    emitInput (Resize(width, height))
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
            | Some (WlPointerEvent.Button(_serial, _time, button, state)) ->
                let pressed = state = (uint32 WlPointerButtonState.Pressed)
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
            | Some (WlPointerEvent.Enter(_serial, _surface, surfaceX, surfaceY)) ->
                mouseX <- float surfaceX / 256.0
                mouseY <- float surfaceY / 256.0
                emitInput (MouseMove(mouseX, mouseY))
            | Some (WlPointerEvent.Leave _) ->
                emitInput MouseLeave
            | Some (WlPointerEvent.Frame) -> ()
            | _ -> ()

        | "wl_keyboard" ->
            match decodeWlKeyboardEvent payload opcode with
            | Some (WlKeyboardEvent.Key(_serial, _time, key, state)) ->
                let pressed = state = (uint32 WlKeyboardKeyState.Pressed)
                let keycode = int key + 8  // Linux evdev to X11 keycode
                if pressed then emitInput (KeyDown(keycode, uint32 key))
                else emitInput (KeyUp(keycode, uint32 key))
                this.ScheduleRedraw()
            | Some (WlKeyboardEvent.Keymap _) -> ()
            | Some (WlKeyboardEvent.Enter _) -> ()
            | Some (WlKeyboardEvent.Leave _) -> ()
            | Some (WlKeyboardEvent.Modifiers _) -> ()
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
            let syncId = client.AllocId()
            client.RegisterObject(syncId, "wl_callback")
            this.Send(fun arr -> let buf = Span arr in encodeWlDisplaySync buf 1u syncId)

            // Start receiving
            client.SubmitRecv()

            // Run event loop - wait for globals, then create surface
            running <- true
            let mutable surfaceCreated = false

            // Use a timer to create surface after globals arrive
            loop.AddTimer(50, fun () ->
                if not surfaceCreated && compositorId <> 0u && xdgWmBaseId <> 0u && shmGlobalId <> 0u then
                    this.CreateSurface()
                    surfaceCreated <- true
                    false  // Don't repeat
                else
                    not surfaceCreated  // Keep trying until surface is created
            ) |> ignore

            // Register eventfd for wake-up
            loop.AddFd(wakeFd, Composit.EventLoop.PollFlags.In, fun (_fd, _flags, _mem) ->
                WindowNative.drain wakeFd
            ) |> ignore

            while running do
                loop.Dispatch(1000) |> ignore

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

    /// Create a Wayland window
    static member Create(title, width, height) : IWindow =
        WaylandWindow(title, width, height) :> IWindow
