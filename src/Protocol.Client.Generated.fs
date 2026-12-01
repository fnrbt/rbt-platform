/// Auto-generated Wayland Client Protocol Encoders/Decoders
/// Generated from wayland.xml and xdg-shell.xml
/// DO NOT EDIT - regenerate with: dotnet fsi tools/GenerateProtocol.fsx
module Rbt.Platform.WlProtocol

open System

// Wire format helpers (inline to avoid circular dependency)
module private Wire =
    open System.Buffers.Binary

    [<Struct>]
    type MessageHeader = { ObjectId: uint32; Size: uint16; Opcode: uint16 }

    let readInt (span: ReadOnlySpan<byte>) off = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(off)), off + 4
    let readUint (span: ReadOnlySpan<byte>) off = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(off)), off + 4
    let readNewId (span: ReadOnlySpan<byte>) off = readUint span off
    let readObject (span: ReadOnlySpan<byte>) off = readUint span off
    let readNullableObject (span: ReadOnlySpan<byte>) off =
        let id, o = readUint span off
        (if id = 0u then None else Some id), o
    let readString (span: ReadOnlySpan<byte>) off =
        let len, o = readUint span off
        let str = Text.Encoding.UTF8.GetString(span.Slice(o, int len - 1))
        str, o + ((int len + 3) &&& ~~~3)
    let readNullableString (span: ReadOnlySpan<byte>) off =
        let len, o = readUint span off
        if len = 0u then None, o
        else
            let str = Text.Encoding.UTF8.GetString(span.Slice(o, int len - 1))
            Some str, o + ((int len + 3) &&& ~~~3)
    let readArray (span: ReadOnlySpan<byte>) off =
        let len, o = readUint span off
        let arr = span.Slice(o, int len).ToArray()
        arr, o + ((int len + 3) &&& ~~~3)
    let writeHeader (span: Span<byte>) (h: MessageHeader) =
        BinaryPrimitives.WriteUInt32LittleEndian(span, h.ObjectId)
        BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(4), (uint32 h.Size <<< 16) ||| uint32 h.Opcode)
    let writeInt (span: Span<byte>) off v = BinaryPrimitives.WriteInt32LittleEndian(span.Slice(off), v); off + 4
    let writeUint (span: Span<byte>) off v = BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(off), v); off + 4
    let writeString (span: Span<byte>) off (s: string) =
        // allow-null strings encode as a 0-length array (no content); a
        // non-null empty string encodes as length 1 (just the NUL).
        if isNull s then writeUint span off 0u
        else
        let bytes = Text.Encoding.UTF8.GetBytes(s + "\x00")
        let o = writeUint span off (uint32 bytes.Length)
        bytes.CopyTo(span.Slice(o))
        o + ((bytes.Length + 3) &&& ~~~3)
    let writeArray (span: Span<byte>) off (arr: byte[]) =
        let o = writeUint span off (uint32 arr.Length)
        arr.CopyTo(span.Slice(o))
        o + ((arr.Length + 3) &&& ~~~3)

open Wire

// ============================================================================
// Enum Types
// ============================================================================

type WlDisplayError =
    | InvalidObject = 0u
    | InvalidMethod = 1u
    | NoMemory = 2u
    | Implementation = 3u

type WlShmError =
    | InvalidFormat = 0u
    | InvalidStride = 1u
    | InvalidFd = 2u

type WlShmFormat =
    | Argb8888 = 0u
    | Xrgb8888 = 1u
    | C8 = 538982467u
    | Rgb332 = 943867730u
    | Bgr233 = 944916290u
    | Xrgb4444 = 842093144u
    | Xbgr4444 = 842089048u
    | Rgbx4444 = 842094674u
    | Bgrx4444 = 842094658u
    | Argb4444 = 842093121u
    | Abgr4444 = 842089025u
    | Rgba4444 = 842088786u
    | Bgra4444 = 842088770u
    | Xrgb1555 = 892424792u
    | Xbgr1555 = 892420696u
    | Rgbx5551 = 892426322u
    | Bgrx5551 = 892426306u
    | Argb1555 = 892424769u
    | Abgr1555 = 892420673u
    | Rgba5551 = 892420434u
    | Bgra5551 = 892420418u
    | Rgb565 = 909199186u
    | Bgr565 = 909199170u
    | Rgb888 = 875710290u
    | Bgr888 = 875710274u
    | Xbgr8888 = 875709016u
    | Rgbx8888 = 875714642u
    | Bgrx8888 = 875714626u
    | Abgr8888 = 875708993u
    | Rgba8888 = 875708754u
    | Bgra8888 = 875708738u
    | Xrgb2101010 = 808669784u
    | Xbgr2101010 = 808665688u
    | Rgbx1010102 = 808671314u
    | Bgrx1010102 = 808671298u
    | Argb2101010 = 808669761u
    | Abgr2101010 = 808665665u
    | Rgba1010102 = 808665426u
    | Bgra1010102 = 808665410u
    | Yuyv = 1448695129u
    | Yvyu = 1431918169u
    | Uyvy = 1498831189u
    | Vyuy = 1498765654u
    | Ayuv = 1448433985u
    | Nv12 = 842094158u
    | Nv21 = 825382478u
    | Nv16 = 909203022u
    | Nv61 = 825644622u
    | Yuv410 = 961959257u
    | Yvu410 = 961893977u
    | Yuv411 = 825316697u
    | Yvu411 = 825316953u
    | Yuv420 = 842093913u
    | Yvu420 = 842094169u
    | Yuv422 = 909202777u
    | Yvu422 = 909203033u
    | Yuv444 = 875713881u
    | Yvu444 = 875714137u
    | R8 = 538982482u
    | R16 = 540422482u
    | Rg88 = 943212370u
    | Gr88 = 943215175u
    | Rg1616 = 842221394u
    | Gr1616 = 842224199u
    | Xrgb16161616f = 1211388504u
    | Xbgr16161616f = 1211384408u
    | Argb16161616f = 1211388481u
    | Abgr16161616f = 1211384385u
    | Xyuv8888 = 1448434008u
    | Vuy888 = 875713878u
    | Vuy101010 = 808670550u
    | Y210 = 808530521u
    | Y212 = 842084953u
    | Y216 = 909193817u
    | Y410 = 808531033u
    | Y412 = 842085465u
    | Y416 = 909194329u
    | Xvyu2101010 = 808670808u
    | Xvyu1216161616 = 909334104u
    | Xvyu16161616 = 942954072u
    | Y0l0 = 810299481u
    | X0l0 = 810299480u
    | Y0l2 = 843853913u
    | X0l2 = 843853912u
    | Yuv4208bit = 942691673u
    | Yuv42010bit = 808539481u
    | Xrgb8888A8 = 943805016u
    | Xbgr8888A8 = 943800920u
    | Rgbx8888A8 = 943806546u
    | Bgrx8888A8 = 943806530u
    | Rgb888A8 = 943798354u
    | Bgr888A8 = 943798338u
    | Rgb565A8 = 943797586u
    | Bgr565A8 = 943797570u
    | Nv24 = 875714126u
    | Nv42 = 842290766u
    | P210 = 808530512u
    | P010 = 808530000u
    | P012 = 842084432u
    | P016 = 909193296u
    | Axbxgxrx106106106106 = 808534593u
    | Nv15 = 892425806u
    | Q410 = 808531025u
    | Q401 = 825242705u
    | Xrgb16161616 = 942953048u
    | Xbgr16161616 = 942948952u
    | Argb16161616 = 942953025u
    | Abgr16161616 = 942948929u
    | C1 = 538980675u
    | C2 = 538980931u
    | C4 = 538981443u
    | D1 = 538980676u
    | D2 = 538980932u
    | D4 = 538981444u
    | D8 = 538982468u
    | R1 = 538980690u
    | R2 = 538980946u
    | R4 = 538981458u
    | R10 = 540029266u
    | R12 = 540160338u
    | Avuy8888 = 1498764865u
    | Xvuy8888 = 1498764888u
    | P030 = 808661072u
    | Rgb161616 = 942950226u
    | Bgr161616 = 942950210u
    | R16f = 1210064978u
    | Gr1616f = 1210077767u
    | Bgr161616f = 1213351746u
    | R32f = 1176510546u
    | Gr3232f = 1176523335u
    | Bgr323232f = 1179797314u
    | Abgr32323232f = 1178092097u
    | Nv20 = 808605262u
    | Nv30 = 808670798u
    | S010 = 808530003u
    | S210 = 808530515u
    | S410 = 808531027u
    | S012 = 842084435u
    | S212 = 842084947u
    | S412 = 842085459u
    | S016 = 909193299u
    | S216 = 909193811u
    | S416 = 909194323u

type WlDataOfferError =
    | InvalidFinish = 0u
    | InvalidActionMask = 1u
    | InvalidAction = 2u
    | InvalidOffer = 3u

type WlDataSourceError =
    | InvalidActionMask = 0u
    | InvalidSource = 1u

type WlDataDeviceError =
    | Role = 0u
    | UsedSource = 1u

[<Flags>]
type WlDataDeviceManagerDndAction =
    | None = 0u
    | Copy = 1u
    | Move = 2u
    | Ask = 4u

type WlShellError =
    | Role = 0u

[<Flags>]
type WlShellSurfaceResize =
    | None = 0u
    | Top = 1u
    | Bottom = 2u
    | Left = 4u
    | TopLeft = 5u
    | BottomLeft = 6u
    | Right = 8u
    | TopRight = 9u
    | BottomRight = 10u

[<Flags>]
type WlShellSurfaceTransient =
    | Inactive = 1u

type WlShellSurfaceFullscreenMethod =
    | Default = 0u
    | Scale = 1u
    | Driver = 2u
    | Fill = 3u

type WlSurfaceError =
    | InvalidScale = 0u
    | InvalidTransform = 1u
    | InvalidSize = 2u
    | InvalidOffset = 3u
    | DefunctRoleObject = 4u

[<Flags>]
type WlSeatCapability =
    | Pointer = 1u
    | Keyboard = 2u
    | Touch = 4u

type WlSeatError =
    | MissingCapability = 0u

type WlPointerError =
    | Role = 0u

type WlPointerButtonState =
    | Released = 0u
    | Pressed = 1u

type WlPointerAxis =
    | VerticalScroll = 0u
    | HorizontalScroll = 1u

type WlPointerAxisSource =
    | Wheel = 0u
    | Finger = 1u
    | Continuous = 2u
    | WheelTilt = 3u

type WlPointerAxisRelativeDirection =
    | Identical = 0u
    | Inverted = 1u

type WlKeyboardKeymapFormat =
    | NoKeymap = 0u
    | XkbV1 = 1u

type WlKeyboardKeyState =
    | Released = 0u
    | Pressed = 1u
    | Repeated = 2u

type WlOutputSubpixel =
    | Unknown = 0u
    | None = 1u
    | HorizontalRgb = 2u
    | HorizontalBgr = 3u
    | VerticalRgb = 4u
    | VerticalBgr = 5u

type WlOutputTransform =
    | Normal = 0u
    | _90 = 1u
    | _180 = 2u
    | _270 = 3u
    | Flipped = 4u
    | Flipped90 = 5u
    | Flipped180 = 6u
    | Flipped270 = 7u

[<Flags>]
type WlOutputMode =
    | Current = 1u
    | Preferred = 2u

type WlSubcompositorError =
    | BadSurface = 0u
    | BadParent = 1u

type WlSubsurfaceError =
    | BadSurface = 0u

type XdgWmBaseError =
    | Role = 0u
    | DefunctSurfaces = 1u
    | NotTheTopmostPopup = 2u
    | InvalidPopupParent = 3u
    | InvalidSurfaceState = 4u
    | InvalidPositioner = 5u
    | Unresponsive = 6u

type XdgPositionerError =
    | InvalidInput = 0u

type XdgPositionerAnchor =
    | None = 0u
    | Top = 1u
    | Bottom = 2u
    | Left = 3u
    | Right = 4u
    | TopLeft = 5u
    | BottomLeft = 6u
    | TopRight = 7u
    | BottomRight = 8u

type XdgPositionerGravity =
    | None = 0u
    | Top = 1u
    | Bottom = 2u
    | Left = 3u
    | Right = 4u
    | TopLeft = 5u
    | BottomLeft = 6u
    | TopRight = 7u
    | BottomRight = 8u

[<Flags>]
type XdgPositionerConstraintAdjustment =
    | None = 0u
    | SlideX = 1u
    | SlideY = 2u
    | FlipX = 4u
    | FlipY = 8u
    | ResizeX = 16u
    | ResizeY = 32u

type XdgSurfaceError =
    | NotConstructed = 1u
    | AlreadyConstructed = 2u
    | UnconfiguredBuffer = 3u
    | InvalidSerial = 4u
    | InvalidSize = 5u
    | DefunctRoleObject = 6u

type XdgToplevelError =
    | InvalidResizeEdge = 0u
    | InvalidParent = 1u
    | InvalidSize = 2u

type XdgToplevelResizeEdge =
    | None = 0u
    | Top = 1u
    | Bottom = 2u
    | Left = 4u
    | TopLeft = 5u
    | BottomLeft = 6u
    | Right = 8u
    | TopRight = 9u
    | BottomRight = 10u

type XdgToplevelState =
    | Maximized = 1u
    | Fullscreen = 2u
    | Resizing = 3u
    | Activated = 4u
    | TiledLeft = 5u
    | TiledRight = 6u
    | TiledTop = 7u
    | TiledBottom = 8u
    | Suspended = 9u
    | ConstrainedLeft = 10u
    | ConstrainedRight = 11u
    | ConstrainedTop = 12u
    | ConstrainedBottom = 13u

type XdgToplevelWmCapabilities =
    | WindowMenu = 1u
    | Maximize = 2u
    | Fullscreen = 3u
    | Minimize = 4u

type XdgPopupError =
    | InvalidGrab = 0u

type ZwlrForeignToplevelHandleV1State =
    | Maximized = 0u
    | Minimized = 1u
    | Activated = 2u
    | Fullscreen = 3u

type ZwlrForeignToplevelHandleV1Error =
    | InvalidRectangle = 0u

type ZwpTextInputV3ChangeCause =
    | InputMethod = 0u
    | Other = 1u

[<Flags>]
type ZwpTextInputV3ContentHint =
    | None = 0u
    | Completion = 1u
    | Spellcheck = 2u
    | AutoCapitalization = 4u
    | Lowercase = 8u
    | Uppercase = 16u
    | Titlecase = 32u
    | HiddenText = 64u
    | SensitiveData = 128u
    | Latin = 256u
    | Multiline = 512u

type ZwpTextInputV3ContentPurpose =
    | Normal = 0u
    | Alpha = 1u
    | Digits = 2u
    | Number = 3u
    | Phone = 4u
    | Url = 5u
    | Email = 6u
    | Name = 7u
    | Password = 8u
    | Pin = 9u
    | Date = 10u
    | Time = 11u
    | Datetime = 12u
    | Terminal = 13u

type ZwpInputMethodV2Error =
    | Role = 0u

type ZwpVirtualKeyboardV1Error =
    | NoKeymap = 0u

type ZwpVirtualKeyboardManagerV1Error =
    | Unauthorized = 0u

type ZwlrOutputHeadV1AdaptiveSyncState =
    | Disabled = 0u
    | Enabled = 1u

type ZwlrOutputConfigurationV1Error =
    | AlreadyConfiguredHead = 1u
    | UnconfiguredHead = 2u
    | AlreadyUsed = 3u

type ZwlrOutputConfigurationHeadV1Error =
    | AlreadySet = 1u
    | InvalidMode = 2u
    | InvalidCustomMode = 3u
    | InvalidTransform = 4u
    | InvalidScale = 5u
    | InvalidAdaptiveSyncState = 6u

type ZwlrDataControlDeviceV1Error =
    | UsedSource = 1u

type ZwlrDataControlSourceV1Error =
    | InvalidOffer = 1u

type ExtSessionLockV1Error =
    | InvalidDestroy = 0u
    | InvalidUnlock = 1u
    | Role = 2u
    | DuplicateOutput = 3u
    | AlreadyConstructed = 4u

type ExtSessionLockSurfaceV1Error =
    | CommitBeforeFirstAck = 0u
    | NullBuffer = 1u
    | DimensionsMismatch = 2u
    | InvalidSerial = 3u

type WpCursorShapeDeviceV1Shape =
    | Default = 1u
    | ContextMenu = 2u
    | Help = 3u
    | Pointer = 4u
    | Progress = 5u
    | Wait = 6u
    | Cell = 7u
    | Crosshair = 8u
    | Text = 9u
    | VerticalText = 10u
    | Alias = 11u
    | Copy = 12u
    | Move = 13u
    | NoDrop = 14u
    | NotAllowed = 15u
    | Grab = 16u
    | Grabbing = 17u
    | EResize = 18u
    | NResize = 19u
    | NeResize = 20u
    | NwResize = 21u
    | SResize = 22u
    | SeResize = 23u
    | SwResize = 24u
    | WResize = 25u
    | EwResize = 26u
    | NsResize = 27u
    | NeswResize = 28u
    | NwseResize = 29u
    | ColResize = 30u
    | RowResize = 31u
    | AllScroll = 32u
    | ZoomIn = 33u
    | ZoomOut = 34u
    | DndAsk = 35u
    | AllResize = 36u

type WpCursorShapeDeviceV1Error =
    | InvalidShape = 1u

type ZxdgToplevelDecorationV1Error =
    | UnconfiguredBuffer = 0u
    | AlreadyConstructed = 1u
    | Orphaned = 2u
    | InvalidMode = 3u

type ZxdgToplevelDecorationV1Mode =
    | ClientSide = 1u
    | ServerSide = 2u

// ============================================================================
// Event Types (Server -> Client)
// ============================================================================

type WlDisplayEvent =
    | Error of objectId: uint32 * code: uint32 * message: string
    | DeleteId of id: uint32

type WlRegistryEvent =
    | Global of name: uint32 * interface_: string * version: uint32
    | GlobalRemove of name: uint32

type WlCallbackEvent =
    | Done of callbackData: uint32

type WlShmEvent =
    | Format of format: uint32

type WlBufferEvent =
    | Release

type WlDataOfferEvent =
    | Offer of mimeType: string
    | SourceActions of sourceActions: uint32
    | Action of dndAction: uint32

type WlDataSourceEvent =
    | Target of mimeType: string option
    | Send of mimeType: string * fd: int
    | Cancelled
    | DndDropPerformed
    | DndFinished
    | Action of dndAction: uint32

type WlDataDeviceEvent =
    | DataOffer of id: uint32
    | Enter of serial: uint32 * surface: uint32 * x: int * y: int * id: uint32 option
    | Leave
    | Motion of time: uint32 * x: int * y: int
    | Drop
    | Selection of id: uint32 option

type WlShellSurfaceEvent =
    | Ping of serial: uint32
    | Configure of edges: uint32 * width: int * height: int
    | PopupDone

type WlSurfaceEvent =
    | Enter of output: uint32
    | Leave of output: uint32
    | PreferredBufferScale of factor: int
    | PreferredBufferTransform of transform: uint32

type WlSeatEvent =
    | Capabilities of capabilities: uint32
    | Name of name: string

type WlPointerEvent =
    | Enter of serial: uint32 * surface: uint32 * surfaceX: int * surfaceY: int
    | Leave of serial: uint32 * surface: uint32
    | Motion of time: uint32 * surfaceX: int * surfaceY: int
    | Button of serial: uint32 * time: uint32 * button: uint32 * state: uint32
    | Axis of time: uint32 * axis: uint32 * value: int
    | Frame
    | AxisSource of axisSource: uint32
    | AxisStop of time: uint32 * axis: uint32
    | AxisDiscrete of axis: uint32 * discrete: int
    | AxisValue120 of axis: uint32 * value120: int
    | AxisRelativeDirection of axis: uint32 * direction: uint32

type WlKeyboardEvent =
    | Keymap of format: uint32 * fd: int * size: uint32
    | Enter of serial: uint32 * surface: uint32 * keys: byte[]
    | Leave of serial: uint32 * surface: uint32
    | Key of serial: uint32 * time: uint32 * key: uint32 * state: uint32
    | Modifiers of serial: uint32 * modsDepressed: uint32 * modsLatched: uint32 * modsLocked: uint32 * group: uint32
    | RepeatInfo of rate: int * delay: int

type WlTouchEvent =
    | Down of serial: uint32 * time: uint32 * surface: uint32 * id: int * x: int * y: int
    | Up of serial: uint32 * time: uint32 * id: int
    | Motion of time: uint32 * id: int * x: int * y: int
    | Frame
    | Cancel
    | Shape of id: int * major: int * minor: int
    | Orientation of id: int * orientation: int

type WlOutputEvent =
    | Geometry of x: int * y: int * physicalWidth: int * physicalHeight: int * subpixel: int * make: string * model: string * transform: int
    | Mode of flags: uint32 * width: int * height: int * refresh: int
    | Done
    | Scale of factor: int
    | Name of name: string
    | Description of description: string

type XdgWmBaseEvent =
    | Ping of serial: uint32

type XdgSurfaceEvent =
    | Configure of serial: uint32

type XdgToplevelEvent =
    | Configure of width: int * height: int * states: byte[]
    | Close
    | ConfigureBounds of width: int * height: int
    | WmCapabilities of capabilities: byte[]

type XdgPopupEvent =
    | Configure of x: int * y: int * width: int * height: int
    | PopupDone
    | Repositioned of token: uint32

type ZwpPrimarySelectionDeviceV1Event =
    | DataOffer of offer: uint32
    | Selection of id: uint32 option

type ZwpPrimarySelectionOfferV1Event =
    | Offer of mimeType: string

type ZwpPrimarySelectionSourceV1Event =
    | Send of mimeType: string * fd: int
    | Cancelled

type ZwlrForeignToplevelManagerV1Event =
    | Toplevel of toplevel: uint32
    | Finished

type ZwlrForeignToplevelHandleV1Event =
    | Title of title: string
    | AppId of appId: string
    | OutputEnter of output: uint32
    | OutputLeave of output: uint32
    | State of state: byte[]
    | Done
    | Closed
    | Parent of parent: uint32 option

type ZwpTextInputV3Event =
    | Enter of surface: uint32
    | Leave of surface: uint32
    | PreeditString of text: string option * cursorBegin: int * cursorEnd: int
    | CommitString of text: string option
    | DeleteSurroundingText of beforeLength: uint32 * afterLength: uint32
    | Done of serial: uint32

type ZwpInputMethodV2Event =
    | Activate
    | Deactivate
    | SurroundingText of text: string * cursor: uint32 * anchor: uint32
    | TextChangeCause of cause: uint32
    | ContentType of hint: uint32 * purpose: uint32
    | Done
    | Unavailable

type ZwpInputPopupSurfaceV2Event =
    | TextInputRectangle of x: int * y: int * width: int * height: int

type ZwpInputMethodKeyboardGrabV2Event =
    | Keymap of format: uint32 * fd: int * size: uint32
    | Key of serial: uint32 * time: uint32 * key: uint32 * state: uint32
    | Modifiers of serial: uint32 * modsDepressed: uint32 * modsLatched: uint32 * modsLocked: uint32 * group: uint32
    | RepeatInfo of rate: int * delay: int

type ZwlrOutputManagerV1Event =
    | Head of head: uint32
    | Done of serial: uint32
    | Finished

type ZwlrOutputHeadV1Event =
    | Name of name: string
    | Description of description: string
    | PhysicalSize of width: int * height: int
    | Mode of mode: uint32
    | Enabled of enabled: int
    | CurrentMode of mode: uint32
    | Position of x: int * y: int
    | Transform of transform: int
    | Scale of scale: int
    | Finished
    | Make of make: string
    | Model of model: string
    | SerialNumber of serialNumber: string
    | AdaptiveSync of state: uint32

type ZwlrOutputModeV1Event =
    | Size of width: int * height: int
    | Refresh of refresh: int
    | Preferred
    | Finished

type ZwlrOutputConfigurationV1Event =
    | Succeeded
    | Failed
    | Cancelled

type ZwlrDataControlDeviceV1Event =
    | DataOffer of id: uint32
    | Selection of id: uint32 option
    | Finished
    | PrimarySelection of id: uint32 option

type ZwlrDataControlSourceV1Event =
    | Send of mimeType: string * fd: int
    | Cancelled

type ZwlrDataControlOfferV1Event =
    | Offer of mimeType: string

type ExtIdleNotificationV1Event =
    | Idled
    | Resumed

type ExtSessionLockV1Event =
    | Locked
    | Finished

type ExtSessionLockSurfaceV1Event =
    | Configure of serial: uint32 * width: uint32 * height: uint32

type ZxdgToplevelDecorationV1Event =
    | Configure of mode: uint32

// ============================================================================
// Request Encoders (Client -> Server)
// ============================================================================

let encodeWlDisplaySync (buf: Span<byte>) wlDisplayId callback =
    writeHeader buf { ObjectId = wlDisplayId; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off callback
    12

let encodeWlDisplayGetRegistry (buf: Span<byte>) wlDisplayId registry =
    writeHeader buf { ObjectId = wlDisplayId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off registry
    12

let encodeWlRegistryBind (buf: Span<byte>) wlRegistryId name idInterfaceName idInterfaceVersion id =
    writeHeader buf { ObjectId = wlRegistryId; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off name
    off <- writeString buf off idInterfaceName
    off <- writeUint buf off idInterfaceVersion
    off <- writeUint buf off id
    writeHeader buf { ObjectId = wlRegistryId; Size = uint16 off; Opcode = 0us }
    off

let encodeWlCompositorCreateSurface (buf: Span<byte>) wlCompositorId id =
    writeHeader buf { ObjectId = wlCompositorId; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlCompositorCreateRegion (buf: Span<byte>) wlCompositorId id =
    writeHeader buf { ObjectId = wlCompositorId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlShmPoolCreateBuffer (buf: Span<byte>) wlShmPoolId id offset width height stride format =
    writeHeader buf { ObjectId = wlShmPoolId; Size = 32us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeInt buf off offset
    off <- writeInt buf off width
    off <- writeInt buf off height
    off <- writeInt buf off stride
    off <- writeUint buf off format
    32

let encodeWlShmPoolDestroy (buf: Span<byte>) wlShmPoolId =
    writeHeader buf { ObjectId = wlShmPoolId; Size = 8us; Opcode = 1us }
    8

let encodeWlShmPoolResize (buf: Span<byte>) wlShmPoolId size =
    writeHeader buf { ObjectId = wlShmPoolId; Size = 12us; Opcode = 2us }
    let mutable off = 8
    off <- writeInt buf off size
    12

let encodeWlShmCreatePool (buf: Span<byte>) wlShmId id fd size =
    writeHeader buf { ObjectId = wlShmId; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeInt buf off size
    16

let encodeWlShmRelease (buf: Span<byte>) wlShmId =
    writeHeader buf { ObjectId = wlShmId; Size = 8us; Opcode = 1us }
    8

let encodeWlBufferDestroy (buf: Span<byte>) wlBufferId =
    writeHeader buf { ObjectId = wlBufferId; Size = 8us; Opcode = 0us }
    8

let encodeWlDataOfferAccept (buf: Span<byte>) wlDataOfferId serial mimeType =
    writeHeader buf { ObjectId = wlDataOfferId; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off serial
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = wlDataOfferId; Size = uint16 off; Opcode = 0us }
    off

let encodeWlDataOfferReceive (buf: Span<byte>) wlDataOfferId mimeType fd =
    writeHeader buf { ObjectId = wlDataOfferId; Size = 0us; Opcode = 1us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = wlDataOfferId; Size = uint16 off; Opcode = 1us }
    off

let encodeWlDataOfferDestroy (buf: Span<byte>) wlDataOfferId =
    writeHeader buf { ObjectId = wlDataOfferId; Size = 8us; Opcode = 2us }
    8

let encodeWlDataOfferFinish (buf: Span<byte>) wlDataOfferId =
    writeHeader buf { ObjectId = wlDataOfferId; Size = 8us; Opcode = 3us }
    8

let encodeWlDataOfferSetActions (buf: Span<byte>) wlDataOfferId dndActions preferredAction =
    writeHeader buf { ObjectId = wlDataOfferId; Size = 16us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off dndActions
    off <- writeUint buf off preferredAction
    16

let encodeWlDataSourceOffer (buf: Span<byte>) wlDataSourceId mimeType =
    writeHeader buf { ObjectId = wlDataSourceId; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = wlDataSourceId; Size = uint16 off; Opcode = 0us }
    off

let encodeWlDataSourceDestroy (buf: Span<byte>) wlDataSourceId =
    writeHeader buf { ObjectId = wlDataSourceId; Size = 8us; Opcode = 1us }
    8

let encodeWlDataSourceSetActions (buf: Span<byte>) wlDataSourceId dndActions =
    writeHeader buf { ObjectId = wlDataSourceId; Size = 12us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off dndActions
    12

let encodeWlDataDeviceStartDrag (buf: Span<byte>) wlDataDeviceId source origin icon serial =
    writeHeader buf { ObjectId = wlDataDeviceId; Size = 24us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off source
    off <- writeUint buf off origin
    off <- writeUint buf off icon
    off <- writeUint buf off serial
    24

let encodeWlDataDeviceSetSelection (buf: Span<byte>) wlDataDeviceId source serial =
    writeHeader buf { ObjectId = wlDataDeviceId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off source
    off <- writeUint buf off serial
    16

let encodeWlDataDeviceRelease (buf: Span<byte>) wlDataDeviceId =
    writeHeader buf { ObjectId = wlDataDeviceId; Size = 8us; Opcode = 2us }
    8

let encodeWlDataDeviceManagerCreateDataSource (buf: Span<byte>) wlDataDeviceManagerId id =
    writeHeader buf { ObjectId = wlDataDeviceManagerId; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlDataDeviceManagerGetDataDevice (buf: Span<byte>) wlDataDeviceManagerId id seat =
    writeHeader buf { ObjectId = wlDataDeviceManagerId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off seat
    16

let encodeWlShellGetShellSurface (buf: Span<byte>) wlShellId id surface =
    writeHeader buf { ObjectId = wlShellId; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off surface
    16

let encodeWlShellSurfacePong (buf: Span<byte>) wlShellSurfaceId serial =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeWlShellSurfaceMove (buf: Span<byte>) wlShellSurfaceId seat serial =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    16

let encodeWlShellSurfaceResize (buf: Span<byte>) wlShellSurfaceId seat serial edges =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 20us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    off <- writeUint buf off edges
    20

let encodeWlShellSurfaceSetToplevel (buf: Span<byte>) wlShellSurfaceId =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 8us; Opcode = 3us }
    8

let encodeWlShellSurfaceSetTransient (buf: Span<byte>) wlShellSurfaceId parent x y flags =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 24us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off parent
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeUint buf off flags
    24

let encodeWlShellSurfaceSetFullscreen (buf: Span<byte>) wlShellSurfaceId method framerate output =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 20us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off method
    off <- writeUint buf off framerate
    off <- writeUint buf off output
    20

let encodeWlShellSurfaceSetPopup (buf: Span<byte>) wlShellSurfaceId seat serial parent x y flags =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 32us; Opcode = 6us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    off <- writeUint buf off parent
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeUint buf off flags
    32

let encodeWlShellSurfaceSetMaximized (buf: Span<byte>) wlShellSurfaceId output =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 12us; Opcode = 7us }
    let mutable off = 8
    off <- writeUint buf off output
    12

let encodeWlShellSurfaceSetTitle (buf: Span<byte>) wlShellSurfaceId title =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 0us; Opcode = 8us }
    let mutable off = 8
    off <- writeString buf off title
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = uint16 off; Opcode = 8us }
    off

let encodeWlShellSurfaceSetClass (buf: Span<byte>) wlShellSurfaceId class_ =
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = 0us; Opcode = 9us }
    let mutable off = 8
    off <- writeString buf off class_
    writeHeader buf { ObjectId = wlShellSurfaceId; Size = uint16 off; Opcode = 9us }
    off

let encodeWlSurfaceDestroy (buf: Span<byte>) wlSurfaceId =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 8us; Opcode = 0us }
    8

let encodeWlSurfaceAttach (buf: Span<byte>) wlSurfaceId buffer x y =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off buffer
    off <- writeInt buf off x
    off <- writeInt buf off y
    20

let encodeWlSurfaceDamage (buf: Span<byte>) wlSurfaceId x y width height =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 24us; Opcode = 2us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeWlSurfaceFrame (buf: Span<byte>) wlSurfaceId callback =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeUint buf off callback
    12

let encodeWlSurfaceSetOpaqueRegion (buf: Span<byte>) wlSurfaceId region =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off region
    12

let encodeWlSurfaceSetInputRegion (buf: Span<byte>) wlSurfaceId region =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 12us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off region
    12

let encodeWlSurfaceCommit (buf: Span<byte>) wlSurfaceId =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 8us; Opcode = 6us }
    8

let encodeWlSurfaceSetBufferTransform (buf: Span<byte>) wlSurfaceId transform =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 12us; Opcode = 7us }
    let mutable off = 8
    off <- writeInt buf off transform
    12

let encodeWlSurfaceSetBufferScale (buf: Span<byte>) wlSurfaceId scale =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 12us; Opcode = 8us }
    let mutable off = 8
    off <- writeInt buf off scale
    12

let encodeWlSurfaceDamageBuffer (buf: Span<byte>) wlSurfaceId x y width height =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 24us; Opcode = 9us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeWlSurfaceOffset (buf: Span<byte>) wlSurfaceId x y =
    writeHeader buf { ObjectId = wlSurfaceId; Size = 16us; Opcode = 10us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    16

let encodeWlSeatGetPointer (buf: Span<byte>) wlSeatId id =
    writeHeader buf { ObjectId = wlSeatId; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlSeatGetKeyboard (buf: Span<byte>) wlSeatId id =
    writeHeader buf { ObjectId = wlSeatId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlSeatGetTouch (buf: Span<byte>) wlSeatId id =
    writeHeader buf { ObjectId = wlSeatId; Size = 12us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeWlSeatRelease (buf: Span<byte>) wlSeatId =
    writeHeader buf { ObjectId = wlSeatId; Size = 8us; Opcode = 3us }
    8

let encodeWlPointerSetCursor (buf: Span<byte>) wlPointerId serial surface hotspotX hotspotY =
    writeHeader buf { ObjectId = wlPointerId; Size = 24us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off serial
    off <- writeUint buf off surface
    off <- writeInt buf off hotspotX
    off <- writeInt buf off hotspotY
    24

let encodeWlPointerRelease (buf: Span<byte>) wlPointerId =
    writeHeader buf { ObjectId = wlPointerId; Size = 8us; Opcode = 1us }
    8

let encodeWlKeyboardRelease (buf: Span<byte>) wlKeyboardId =
    writeHeader buf { ObjectId = wlKeyboardId; Size = 8us; Opcode = 0us }
    8

let encodeWlTouchRelease (buf: Span<byte>) wlTouchId =
    writeHeader buf { ObjectId = wlTouchId; Size = 8us; Opcode = 0us }
    8

let encodeWlOutputRelease (buf: Span<byte>) wlOutputId =
    writeHeader buf { ObjectId = wlOutputId; Size = 8us; Opcode = 0us }
    8

let encodeWlRegionDestroy (buf: Span<byte>) wlRegionId =
    writeHeader buf { ObjectId = wlRegionId; Size = 8us; Opcode = 0us }
    8

let encodeWlRegionAdd (buf: Span<byte>) wlRegionId x y width height =
    writeHeader buf { ObjectId = wlRegionId; Size = 24us; Opcode = 1us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeWlRegionSubtract (buf: Span<byte>) wlRegionId x y width height =
    writeHeader buf { ObjectId = wlRegionId; Size = 24us; Opcode = 2us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeWlSubcompositorDestroy (buf: Span<byte>) wlSubcompositorId =
    writeHeader buf { ObjectId = wlSubcompositorId; Size = 8us; Opcode = 0us }
    8

let encodeWlSubcompositorGetSubsurface (buf: Span<byte>) wlSubcompositorId id surface parent =
    writeHeader buf { ObjectId = wlSubcompositorId; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off surface
    off <- writeUint buf off parent
    20

let encodeWlSubsurfaceDestroy (buf: Span<byte>) wlSubsurfaceId =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 8us; Opcode = 0us }
    8

let encodeWlSubsurfaceSetPosition (buf: Span<byte>) wlSubsurfaceId x y =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    16

let encodeWlSubsurfacePlaceAbove (buf: Span<byte>) wlSubsurfaceId sibling =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 12us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off sibling
    12

let encodeWlSubsurfacePlaceBelow (buf: Span<byte>) wlSubsurfaceId sibling =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeUint buf off sibling
    12

let encodeWlSubsurfaceSetSync (buf: Span<byte>) wlSubsurfaceId =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 8us; Opcode = 4us }
    8

let encodeWlSubsurfaceSetDesync (buf: Span<byte>) wlSubsurfaceId =
    writeHeader buf { ObjectId = wlSubsurfaceId; Size = 8us; Opcode = 5us }
    8

let encodeWlFixesDestroy (buf: Span<byte>) wlFixesId =
    writeHeader buf { ObjectId = wlFixesId; Size = 8us; Opcode = 0us }
    8

let encodeWlFixesDestroyRegistry (buf: Span<byte>) wlFixesId registry =
    writeHeader buf { ObjectId = wlFixesId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off registry
    12

let encodeXdgWmBaseDestroy (buf: Span<byte>) xdgWmBaseId =
    writeHeader buf { ObjectId = xdgWmBaseId; Size = 8us; Opcode = 0us }
    8

let encodeXdgWmBaseCreatePositioner (buf: Span<byte>) xdgWmBaseId id =
    writeHeader buf { ObjectId = xdgWmBaseId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeXdgWmBaseGetXdgSurface (buf: Span<byte>) xdgWmBaseId id surface =
    writeHeader buf { ObjectId = xdgWmBaseId; Size = 16us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off surface
    16

let encodeXdgWmBasePong (buf: Span<byte>) xdgWmBaseId serial =
    writeHeader buf { ObjectId = xdgWmBaseId; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeXdgPositionerDestroy (buf: Span<byte>) xdgPositionerId =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 8us; Opcode = 0us }
    8

let encodeXdgPositionerSetSize (buf: Span<byte>) xdgPositionerId width height =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeInt buf off width
    off <- writeInt buf off height
    16

let encodeXdgPositionerSetAnchorRect (buf: Span<byte>) xdgPositionerId x y width height =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 24us; Opcode = 2us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeXdgPositionerSetAnchor (buf: Span<byte>) xdgPositionerId anchor =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeUint buf off anchor
    12

let encodeXdgPositionerSetGravity (buf: Span<byte>) xdgPositionerId gravity =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off gravity
    12

let encodeXdgPositionerSetConstraintAdjustment (buf: Span<byte>) xdgPositionerId constraintAdjustment =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 12us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off constraintAdjustment
    12

let encodeXdgPositionerSetOffset (buf: Span<byte>) xdgPositionerId x y =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 16us; Opcode = 6us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    16

let encodeXdgPositionerSetReactive (buf: Span<byte>) xdgPositionerId =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 8us; Opcode = 7us }
    8

let encodeXdgPositionerSetParentSize (buf: Span<byte>) xdgPositionerId parentWidth parentHeight =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 16us; Opcode = 8us }
    let mutable off = 8
    off <- writeInt buf off parentWidth
    off <- writeInt buf off parentHeight
    16

let encodeXdgPositionerSetParentConfigure (buf: Span<byte>) xdgPositionerId serial =
    writeHeader buf { ObjectId = xdgPositionerId; Size = 12us; Opcode = 9us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeXdgSurfaceDestroy (buf: Span<byte>) xdgSurfaceId =
    writeHeader buf { ObjectId = xdgSurfaceId; Size = 8us; Opcode = 0us }
    8

let encodeXdgSurfaceGetToplevel (buf: Span<byte>) xdgSurfaceId id =
    writeHeader buf { ObjectId = xdgSurfaceId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeXdgSurfaceGetPopup (buf: Span<byte>) xdgSurfaceId id parent positioner =
    writeHeader buf { ObjectId = xdgSurfaceId; Size = 20us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off parent
    off <- writeUint buf off positioner
    20

let encodeXdgSurfaceSetWindowGeometry (buf: Span<byte>) xdgSurfaceId x y width height =
    writeHeader buf { ObjectId = xdgSurfaceId; Size = 24us; Opcode = 3us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeXdgSurfaceAckConfigure (buf: Span<byte>) xdgSurfaceId serial =
    writeHeader buf { ObjectId = xdgSurfaceId; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeXdgToplevelDestroy (buf: Span<byte>) xdgToplevelId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 8us; Opcode = 0us }
    8

let encodeXdgToplevelSetParent (buf: Span<byte>) xdgToplevelId parent =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off parent
    12

let encodeXdgToplevelSetTitle (buf: Span<byte>) xdgToplevelId title =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 0us; Opcode = 2us }
    let mutable off = 8
    off <- writeString buf off title
    writeHeader buf { ObjectId = xdgToplevelId; Size = uint16 off; Opcode = 2us }
    off

let encodeXdgToplevelSetAppId (buf: Span<byte>) xdgToplevelId appId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 0us; Opcode = 3us }
    let mutable off = 8
    off <- writeString buf off appId
    writeHeader buf { ObjectId = xdgToplevelId; Size = uint16 off; Opcode = 3us }
    off

let encodeXdgToplevelShowWindowMenu (buf: Span<byte>) xdgToplevelId seat serial x y =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 24us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    off <- writeInt buf off x
    off <- writeInt buf off y
    24

let encodeXdgToplevelMove (buf: Span<byte>) xdgToplevelId seat serial =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 16us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    16

let encodeXdgToplevelResize (buf: Span<byte>) xdgToplevelId seat serial edges =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 20us; Opcode = 6us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    off <- writeUint buf off edges
    20

let encodeXdgToplevelSetMaxSize (buf: Span<byte>) xdgToplevelId width height =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 16us; Opcode = 7us }
    let mutable off = 8
    off <- writeInt buf off width
    off <- writeInt buf off height
    16

let encodeXdgToplevelSetMinSize (buf: Span<byte>) xdgToplevelId width height =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 16us; Opcode = 8us }
    let mutable off = 8
    off <- writeInt buf off width
    off <- writeInt buf off height
    16

let encodeXdgToplevelSetMaximized (buf: Span<byte>) xdgToplevelId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 8us; Opcode = 9us }
    8

let encodeXdgToplevelUnsetMaximized (buf: Span<byte>) xdgToplevelId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 8us; Opcode = 10us }
    8

let encodeXdgToplevelSetFullscreen (buf: Span<byte>) xdgToplevelId output =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 12us; Opcode = 11us }
    let mutable off = 8
    off <- writeUint buf off output
    12

let encodeXdgToplevelUnsetFullscreen (buf: Span<byte>) xdgToplevelId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 8us; Opcode = 12us }
    8

let encodeXdgToplevelSetMinimized (buf: Span<byte>) xdgToplevelId =
    writeHeader buf { ObjectId = xdgToplevelId; Size = 8us; Opcode = 13us }
    8

let encodeXdgPopupDestroy (buf: Span<byte>) xdgPopupId =
    writeHeader buf { ObjectId = xdgPopupId; Size = 8us; Opcode = 0us }
    8

let encodeXdgPopupGrab (buf: Span<byte>) xdgPopupId seat serial =
    writeHeader buf { ObjectId = xdgPopupId; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off serial
    16

let encodeXdgPopupReposition (buf: Span<byte>) xdgPopupId positioner token =
    writeHeader buf { ObjectId = xdgPopupId; Size = 16us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off positioner
    off <- writeUint buf off token
    16

let encodeZwpPrimarySelectionDeviceManagerV1CreateSource (buf: Span<byte>) zwpPrimarySelectionDeviceManagerV1Id id =
    writeHeader buf { ObjectId = zwpPrimarySelectionDeviceManagerV1Id; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeZwpPrimarySelectionDeviceManagerV1GetDevice (buf: Span<byte>) zwpPrimarySelectionDeviceManagerV1Id id seat =
    writeHeader buf { ObjectId = zwpPrimarySelectionDeviceManagerV1Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off seat
    16

let encodeZwpPrimarySelectionDeviceManagerV1Destroy (buf: Span<byte>) zwpPrimarySelectionDeviceManagerV1Id =
    writeHeader buf { ObjectId = zwpPrimarySelectionDeviceManagerV1Id; Size = 8us; Opcode = 2us }
    8

let encodeZwpPrimarySelectionDeviceV1SetSelection (buf: Span<byte>) zwpPrimarySelectionDeviceV1Id source serial =
    writeHeader buf { ObjectId = zwpPrimarySelectionDeviceV1Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off source
    off <- writeUint buf off serial
    16

let encodeZwpPrimarySelectionDeviceV1Destroy (buf: Span<byte>) zwpPrimarySelectionDeviceV1Id =
    writeHeader buf { ObjectId = zwpPrimarySelectionDeviceV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwpPrimarySelectionOfferV1Receive (buf: Span<byte>) zwpPrimarySelectionOfferV1Id mimeType fd =
    writeHeader buf { ObjectId = zwpPrimarySelectionOfferV1Id; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = zwpPrimarySelectionOfferV1Id; Size = uint16 off; Opcode = 0us }
    off

let encodeZwpPrimarySelectionOfferV1Destroy (buf: Span<byte>) zwpPrimarySelectionOfferV1Id =
    writeHeader buf { ObjectId = zwpPrimarySelectionOfferV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwpPrimarySelectionSourceV1Offer (buf: Span<byte>) zwpPrimarySelectionSourceV1Id mimeType =
    writeHeader buf { ObjectId = zwpPrimarySelectionSourceV1Id; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = zwpPrimarySelectionSourceV1Id; Size = uint16 off; Opcode = 0us }
    off

let encodeZwpPrimarySelectionSourceV1Destroy (buf: Span<byte>) zwpPrimarySelectionSourceV1Id =
    writeHeader buf { ObjectId = zwpPrimarySelectionSourceV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwlrForeignToplevelManagerV1Stop (buf: Span<byte>) zwlrForeignToplevelManagerV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelManagerV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZwlrForeignToplevelHandleV1SetMaximized (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZwlrForeignToplevelHandleV1UnsetMaximized (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwlrForeignToplevelHandleV1SetMinimized (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 2us }
    8

let encodeZwlrForeignToplevelHandleV1UnsetMinimized (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 3us }
    8

let encodeZwlrForeignToplevelHandleV1Activate (buf: Span<byte>) zwlrForeignToplevelHandleV1Id seat =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off seat
    12

let encodeZwlrForeignToplevelHandleV1Close (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 5us }
    8

let encodeZwlrForeignToplevelHandleV1SetRectangle (buf: Span<byte>) zwlrForeignToplevelHandleV1Id surface x y width height =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 28us; Opcode = 6us }
    let mutable off = 8
    off <- writeUint buf off surface
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    28

let encodeZwlrForeignToplevelHandleV1Destroy (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 7us }
    8

let encodeZwlrForeignToplevelHandleV1SetFullscreen (buf: Span<byte>) zwlrForeignToplevelHandleV1Id output =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 12us; Opcode = 8us }
    let mutable off = 8
    off <- writeUint buf off output
    12

let encodeZwlrForeignToplevelHandleV1UnsetFullscreen (buf: Span<byte>) zwlrForeignToplevelHandleV1Id =
    writeHeader buf { ObjectId = zwlrForeignToplevelHandleV1Id; Size = 8us; Opcode = 9us }
    8

let encodeZwpTextInputV3Destroy (buf: Span<byte>) zwpTextInputV3Id =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 8us; Opcode = 0us }
    8

let encodeZwpTextInputV3Enable (buf: Span<byte>) zwpTextInputV3Id =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 8us; Opcode = 1us }
    8

let encodeZwpTextInputV3Disable (buf: Span<byte>) zwpTextInputV3Id =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 8us; Opcode = 2us }
    8

let encodeZwpTextInputV3SetSurroundingText (buf: Span<byte>) zwpTextInputV3Id text cursor anchor =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 0us; Opcode = 3us }
    let mutable off = 8
    off <- writeString buf off text
    off <- writeInt buf off cursor
    off <- writeInt buf off anchor
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = uint16 off; Opcode = 3us }
    off

let encodeZwpTextInputV3SetTextChangeCause (buf: Span<byte>) zwpTextInputV3Id cause =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off cause
    12

let encodeZwpTextInputV3SetContentType (buf: Span<byte>) zwpTextInputV3Id hint purpose =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 16us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off hint
    off <- writeUint buf off purpose
    16

let encodeZwpTextInputV3SetCursorRectangle (buf: Span<byte>) zwpTextInputV3Id x y width height =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 24us; Opcode = 6us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    off <- writeInt buf off width
    off <- writeInt buf off height
    24

let encodeZwpTextInputV3Commit (buf: Span<byte>) zwpTextInputV3Id =
    writeHeader buf { ObjectId = zwpTextInputV3Id; Size = 8us; Opcode = 7us }
    8

let encodeZwpTextInputManagerV3Destroy (buf: Span<byte>) zwpTextInputManagerV3Id =
    writeHeader buf { ObjectId = zwpTextInputManagerV3Id; Size = 8us; Opcode = 0us }
    8

let encodeZwpTextInputManagerV3GetTextInput (buf: Span<byte>) zwpTextInputManagerV3Id id seat =
    writeHeader buf { ObjectId = zwpTextInputManagerV3Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off seat
    16

let encodeZwpInputMethodV2CommitString (buf: Span<byte>) zwpInputMethodV2Id text =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off text
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = uint16 off; Opcode = 0us }
    off

let encodeZwpInputMethodV2SetPreeditString (buf: Span<byte>) zwpInputMethodV2Id text cursorBegin cursorEnd =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 0us; Opcode = 1us }
    let mutable off = 8
    off <- writeString buf off text
    off <- writeInt buf off cursorBegin
    off <- writeInt buf off cursorEnd
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = uint16 off; Opcode = 1us }
    off

let encodeZwpInputMethodV2DeleteSurroundingText (buf: Span<byte>) zwpInputMethodV2Id beforeLength afterLength =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 16us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off beforeLength
    off <- writeUint buf off afterLength
    16

let encodeZwpInputMethodV2Commit (buf: Span<byte>) zwpInputMethodV2Id serial =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeZwpInputMethodV2GetInputPopupSurface (buf: Span<byte>) zwpInputMethodV2Id id surface =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 16us; Opcode = 4us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off surface
    16

let encodeZwpInputMethodV2GrabKeyboard (buf: Span<byte>) zwpInputMethodV2Id keyboard =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 12us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off keyboard
    12

let encodeZwpInputMethodV2Destroy (buf: Span<byte>) zwpInputMethodV2Id =
    writeHeader buf { ObjectId = zwpInputMethodV2Id; Size = 8us; Opcode = 6us }
    8

let encodeZwpInputPopupSurfaceV2Destroy (buf: Span<byte>) zwpInputPopupSurfaceV2Id =
    writeHeader buf { ObjectId = zwpInputPopupSurfaceV2Id; Size = 8us; Opcode = 0us }
    8

let encodeZwpInputMethodKeyboardGrabV2Release (buf: Span<byte>) zwpInputMethodKeyboardGrabV2Id =
    writeHeader buf { ObjectId = zwpInputMethodKeyboardGrabV2Id; Size = 8us; Opcode = 0us }
    8

let encodeZwpInputMethodManagerV2GetInputMethod (buf: Span<byte>) zwpInputMethodManagerV2Id seat inputMethod =
    writeHeader buf { ObjectId = zwpInputMethodManagerV2Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off inputMethod
    16

let encodeZwpInputMethodManagerV2Destroy (buf: Span<byte>) zwpInputMethodManagerV2Id =
    writeHeader buf { ObjectId = zwpInputMethodManagerV2Id; Size = 8us; Opcode = 1us }
    8

let encodeZwpVirtualKeyboardV1Keymap (buf: Span<byte>) zwpVirtualKeyboardV1Id format fd size =
    writeHeader buf { ObjectId = zwpVirtualKeyboardV1Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off format
    off <- writeUint buf off size
    16

let encodeZwpVirtualKeyboardV1Key (buf: Span<byte>) zwpVirtualKeyboardV1Id time key state =
    writeHeader buf { ObjectId = zwpVirtualKeyboardV1Id; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off time
    off <- writeUint buf off key
    off <- writeUint buf off state
    20

let encodeZwpVirtualKeyboardV1Modifiers (buf: Span<byte>) zwpVirtualKeyboardV1Id modsDepressed modsLatched modsLocked group =
    writeHeader buf { ObjectId = zwpVirtualKeyboardV1Id; Size = 24us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off modsDepressed
    off <- writeUint buf off modsLatched
    off <- writeUint buf off modsLocked
    off <- writeUint buf off group
    24

let encodeZwpVirtualKeyboardV1Destroy (buf: Span<byte>) zwpVirtualKeyboardV1Id =
    writeHeader buf { ObjectId = zwpVirtualKeyboardV1Id; Size = 8us; Opcode = 3us }
    8

let encodeZwpVirtualKeyboardManagerV1CreateVirtualKeyboard (buf: Span<byte>) zwpVirtualKeyboardManagerV1Id seat id =
    writeHeader buf { ObjectId = zwpVirtualKeyboardManagerV1Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off seat
    off <- writeUint buf off id
    16

let encodeZwlrOutputManagerV1CreateConfiguration (buf: Span<byte>) zwlrOutputManagerV1Id id serial =
    writeHeader buf { ObjectId = zwlrOutputManagerV1Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off serial
    16

let encodeZwlrOutputManagerV1Stop (buf: Span<byte>) zwlrOutputManagerV1Id =
    writeHeader buf { ObjectId = zwlrOutputManagerV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwlrOutputHeadV1Release (buf: Span<byte>) zwlrOutputHeadV1Id =
    writeHeader buf { ObjectId = zwlrOutputHeadV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZwlrOutputModeV1Release (buf: Span<byte>) zwlrOutputModeV1Id =
    writeHeader buf { ObjectId = zwlrOutputModeV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZwlrOutputConfigurationV1EnableHead (buf: Span<byte>) zwlrOutputConfigurationV1Id id head =
    writeHeader buf { ObjectId = zwlrOutputConfigurationV1Id; Size = 16us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off head
    16

let encodeZwlrOutputConfigurationV1DisableHead (buf: Span<byte>) zwlrOutputConfigurationV1Id head =
    writeHeader buf { ObjectId = zwlrOutputConfigurationV1Id; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off head
    12

let encodeZwlrOutputConfigurationV1Apply (buf: Span<byte>) zwlrOutputConfigurationV1Id =
    writeHeader buf { ObjectId = zwlrOutputConfigurationV1Id; Size = 8us; Opcode = 2us }
    8

let encodeZwlrOutputConfigurationV1Test (buf: Span<byte>) zwlrOutputConfigurationV1Id =
    writeHeader buf { ObjectId = zwlrOutputConfigurationV1Id; Size = 8us; Opcode = 3us }
    8

let encodeZwlrOutputConfigurationV1Destroy (buf: Span<byte>) zwlrOutputConfigurationV1Id =
    writeHeader buf { ObjectId = zwlrOutputConfigurationV1Id; Size = 8us; Opcode = 4us }
    8

let encodeZwlrOutputConfigurationHeadV1SetMode (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id mode =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off mode
    12

let encodeZwlrOutputConfigurationHeadV1SetCustomMode (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id width height refresh =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeInt buf off width
    off <- writeInt buf off height
    off <- writeInt buf off refresh
    20

let encodeZwlrOutputConfigurationHeadV1SetPosition (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id x y =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 16us; Opcode = 2us }
    let mutable off = 8
    off <- writeInt buf off x
    off <- writeInt buf off y
    16

let encodeZwlrOutputConfigurationHeadV1SetTransform (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id transform =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 12us; Opcode = 3us }
    let mutable off = 8
    off <- writeInt buf off transform
    12

let encodeZwlrOutputConfigurationHeadV1SetScale (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id scale =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 12us; Opcode = 4us }
    let mutable off = 8
    off <- writeInt buf off scale
    12

let encodeZwlrOutputConfigurationHeadV1SetAdaptiveSync (buf: Span<byte>) zwlrOutputConfigurationHeadV1Id state =
    writeHeader buf { ObjectId = zwlrOutputConfigurationHeadV1Id; Size = 12us; Opcode = 5us }
    let mutable off = 8
    off <- writeUint buf off state
    12

let encodeZwlrDataControlManagerV1CreateDataSource (buf: Span<byte>) zwlrDataControlManagerV1Id id =
    writeHeader buf { ObjectId = zwlrDataControlManagerV1Id; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeZwlrDataControlManagerV1GetDataDevice (buf: Span<byte>) zwlrDataControlManagerV1Id id seat =
    writeHeader buf { ObjectId = zwlrDataControlManagerV1Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off seat
    16

let encodeZwlrDataControlManagerV1Destroy (buf: Span<byte>) zwlrDataControlManagerV1Id =
    writeHeader buf { ObjectId = zwlrDataControlManagerV1Id; Size = 8us; Opcode = 2us }
    8

let encodeZwlrDataControlDeviceV1SetSelection (buf: Span<byte>) zwlrDataControlDeviceV1Id source =
    writeHeader buf { ObjectId = zwlrDataControlDeviceV1Id; Size = 12us; Opcode = 0us }
    let mutable off = 8
    off <- writeUint buf off source
    12

let encodeZwlrDataControlDeviceV1Destroy (buf: Span<byte>) zwlrDataControlDeviceV1Id =
    writeHeader buf { ObjectId = zwlrDataControlDeviceV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwlrDataControlDeviceV1SetPrimarySelection (buf: Span<byte>) zwlrDataControlDeviceV1Id source =
    writeHeader buf { ObjectId = zwlrDataControlDeviceV1Id; Size = 12us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off source
    12

let encodeZwlrDataControlSourceV1Offer (buf: Span<byte>) zwlrDataControlSourceV1Id mimeType =
    writeHeader buf { ObjectId = zwlrDataControlSourceV1Id; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = zwlrDataControlSourceV1Id; Size = uint16 off; Opcode = 0us }
    off

let encodeZwlrDataControlSourceV1Destroy (buf: Span<byte>) zwlrDataControlSourceV1Id =
    writeHeader buf { ObjectId = zwlrDataControlSourceV1Id; Size = 8us; Opcode = 1us }
    8

let encodeZwlrDataControlOfferV1Receive (buf: Span<byte>) zwlrDataControlOfferV1Id mimeType fd =
    writeHeader buf { ObjectId = zwlrDataControlOfferV1Id; Size = 0us; Opcode = 0us }
    let mutable off = 8
    off <- writeString buf off mimeType
    writeHeader buf { ObjectId = zwlrDataControlOfferV1Id; Size = uint16 off; Opcode = 0us }
    off

let encodeZwlrDataControlOfferV1Destroy (buf: Span<byte>) zwlrDataControlOfferV1Id =
    writeHeader buf { ObjectId = zwlrDataControlOfferV1Id; Size = 8us; Opcode = 1us }
    8

let encodeExtIdleNotifierV1Destroy (buf: Span<byte>) extIdleNotifierV1Id =
    writeHeader buf { ObjectId = extIdleNotifierV1Id; Size = 8us; Opcode = 0us }
    8

let encodeExtIdleNotifierV1GetIdleNotification (buf: Span<byte>) extIdleNotifierV1Id id timeout seat =
    writeHeader buf { ObjectId = extIdleNotifierV1Id; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off timeout
    off <- writeUint buf off seat
    20

let encodeExtIdleNotifierV1GetInputIdleNotification (buf: Span<byte>) extIdleNotifierV1Id id timeout seat =
    writeHeader buf { ObjectId = extIdleNotifierV1Id; Size = 20us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off timeout
    off <- writeUint buf off seat
    20

let encodeExtIdleNotificationV1Destroy (buf: Span<byte>) extIdleNotificationV1Id =
    writeHeader buf { ObjectId = extIdleNotificationV1Id; Size = 8us; Opcode = 0us }
    8

let encodeExtSessionLockManagerV1Destroy (buf: Span<byte>) extSessionLockManagerV1Id =
    writeHeader buf { ObjectId = extSessionLockManagerV1Id; Size = 8us; Opcode = 0us }
    8

let encodeExtSessionLockManagerV1Lock (buf: Span<byte>) extSessionLockManagerV1Id id =
    writeHeader buf { ObjectId = extSessionLockManagerV1Id; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    12

let encodeExtSessionLockV1Destroy (buf: Span<byte>) extSessionLockV1Id =
    writeHeader buf { ObjectId = extSessionLockV1Id; Size = 8us; Opcode = 0us }
    8

let encodeExtSessionLockV1GetLockSurface (buf: Span<byte>) extSessionLockV1Id id surface output =
    writeHeader buf { ObjectId = extSessionLockV1Id; Size = 20us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off surface
    off <- writeUint buf off output
    20

let encodeExtSessionLockV1UnlockAndDestroy (buf: Span<byte>) extSessionLockV1Id =
    writeHeader buf { ObjectId = extSessionLockV1Id; Size = 8us; Opcode = 2us }
    8

let encodeExtSessionLockSurfaceV1Destroy (buf: Span<byte>) extSessionLockSurfaceV1Id =
    writeHeader buf { ObjectId = extSessionLockSurfaceV1Id; Size = 8us; Opcode = 0us }
    8

let encodeExtSessionLockSurfaceV1AckConfigure (buf: Span<byte>) extSessionLockSurfaceV1Id serial =
    writeHeader buf { ObjectId = extSessionLockSurfaceV1Id; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off serial
    12

let encodeWpCursorShapeManagerV1Destroy (buf: Span<byte>) wpCursorShapeManagerV1Id =
    writeHeader buf { ObjectId = wpCursorShapeManagerV1Id; Size = 8us; Opcode = 0us }
    8

let encodeWpCursorShapeManagerV1GetPointer (buf: Span<byte>) wpCursorShapeManagerV1Id cursorShapeDevice pointer =
    writeHeader buf { ObjectId = wpCursorShapeManagerV1Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off cursorShapeDevice
    off <- writeUint buf off pointer
    16

let encodeWpCursorShapeManagerV1GetTabletToolV2 (buf: Span<byte>) wpCursorShapeManagerV1Id cursorShapeDevice tabletTool =
    writeHeader buf { ObjectId = wpCursorShapeManagerV1Id; Size = 16us; Opcode = 2us }
    let mutable off = 8
    off <- writeUint buf off cursorShapeDevice
    off <- writeUint buf off tabletTool
    16

let encodeWpCursorShapeDeviceV1Destroy (buf: Span<byte>) wpCursorShapeDeviceV1Id =
    writeHeader buf { ObjectId = wpCursorShapeDeviceV1Id; Size = 8us; Opcode = 0us }
    8

let encodeWpCursorShapeDeviceV1SetShape (buf: Span<byte>) wpCursorShapeDeviceV1Id serial shape =
    writeHeader buf { ObjectId = wpCursorShapeDeviceV1Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off serial
    off <- writeUint buf off shape
    16

let encodeZxdgDecorationManagerV1Destroy (buf: Span<byte>) zxdgDecorationManagerV1Id =
    writeHeader buf { ObjectId = zxdgDecorationManagerV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZxdgDecorationManagerV1GetToplevelDecoration (buf: Span<byte>) zxdgDecorationManagerV1Id id toplevel =
    writeHeader buf { ObjectId = zxdgDecorationManagerV1Id; Size = 16us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off id
    off <- writeUint buf off toplevel
    16

let encodeZxdgToplevelDecorationV1Destroy (buf: Span<byte>) zxdgToplevelDecorationV1Id =
    writeHeader buf { ObjectId = zxdgToplevelDecorationV1Id; Size = 8us; Opcode = 0us }
    8

let encodeZxdgToplevelDecorationV1SetMode (buf: Span<byte>) zxdgToplevelDecorationV1Id mode =
    writeHeader buf { ObjectId = zxdgToplevelDecorationV1Id; Size = 12us; Opcode = 1us }
    let mutable off = 8
    off <- writeUint buf off mode
    12

let encodeZxdgToplevelDecorationV1UnsetMode (buf: Span<byte>) zxdgToplevelDecorationV1Id =
    writeHeader buf { ObjectId = zxdgToplevelDecorationV1Id; Size = 8us; Opcode = 2us }
    8

// ============================================================================
// Event Decoders (Server -> Client)
// ============================================================================

let decodeWlDisplayEvent (payload: ReadOnlySpan<byte>) opcode : WlDisplayEvent option =
    match opcode with
    | 0 -> // error
        let objectId, off = readObject payload 0
        let code, off = readUint payload off
        let message, off = readString payload off
        Some (WlDisplayEvent.Error(objectId, code, message))
    | 1 -> // delete_id
        let id, off = readUint payload 0
        Some (WlDisplayEvent.DeleteId(id))
    | _ -> None

let decodeWlRegistryEvent (payload: ReadOnlySpan<byte>) opcode : WlRegistryEvent option =
    match opcode with
    | 0 -> // global
        let name, off = readUint payload 0
        let interface_, off = readString payload off
        let version, off = readUint payload off
        Some (WlRegistryEvent.Global(name, interface_, version))
    | 1 -> // global_remove
        let name, off = readUint payload 0
        Some (WlRegistryEvent.GlobalRemove(name))
    | _ -> None

let decodeWlCallbackEvent (payload: ReadOnlySpan<byte>) opcode : WlCallbackEvent option =
    match opcode with
    | 0 -> // done
        let callbackData, off = readUint payload 0
        Some (WlCallbackEvent.Done(callbackData))
    | _ -> None

let decodeWlShmEvent (payload: ReadOnlySpan<byte>) opcode : WlShmEvent option =
    match opcode with
    | 0 -> // format
        let format, off = readUint payload 0
        Some (WlShmEvent.Format(format))
    | _ -> None

let decodeWlBufferEvent (payload: ReadOnlySpan<byte>) opcode : WlBufferEvent option =
    match opcode with
    | 0 -> Some WlBufferEvent.Release
    | _ -> None

let decodeWlDataOfferEvent (payload: ReadOnlySpan<byte>) opcode : WlDataOfferEvent option =
    match opcode with
    | 0 -> // offer
        let mimeType, off = readString payload 0
        Some (WlDataOfferEvent.Offer(mimeType))
    | 1 -> // source_actions
        let sourceActions, off = readUint payload 0
        Some (WlDataOfferEvent.SourceActions(sourceActions))
    | 2 -> // action
        let dndAction, off = readUint payload 0
        Some (WlDataOfferEvent.Action(dndAction))
    | _ -> None

let decodeWlDataSourceEvent (payload: ReadOnlySpan<byte>) opcode : WlDataSourceEvent option =
    match opcode with
    | 0 -> // target
        let mimeType, off = readNullableString payload 0
        Some (WlDataSourceEvent.Target(mimeType))
    | 1 -> // send
        let mimeType, off = readString payload 0
        let fd = -1 // fd from ancillary data
        Some (WlDataSourceEvent.Send(mimeType, fd))
    | 2 -> Some WlDataSourceEvent.Cancelled
    | 3 -> Some WlDataSourceEvent.DndDropPerformed
    | 4 -> Some WlDataSourceEvent.DndFinished
    | 5 -> // action
        let dndAction, off = readUint payload 0
        Some (WlDataSourceEvent.Action(dndAction))
    | _ -> None

let decodeWlDataDeviceEvent (payload: ReadOnlySpan<byte>) opcode : WlDataDeviceEvent option =
    match opcode with
    | 0 -> // data_offer
        let id, off = readNewId payload 0
        Some (WlDataDeviceEvent.DataOffer(id))
    | 1 -> // enter
        let serial, off = readUint payload 0
        let surface, off = readObject payload off
        let x, off = readInt payload off
        let y, off = readInt payload off
        let id, off = readNullableObject payload off
        Some (WlDataDeviceEvent.Enter(serial, surface, x, y, id))
    | 2 -> Some WlDataDeviceEvent.Leave
    | 3 -> // motion
        let time, off = readUint payload 0
        let x, off = readInt payload off
        let y, off = readInt payload off
        Some (WlDataDeviceEvent.Motion(time, x, y))
    | 4 -> Some WlDataDeviceEvent.Drop
    | 5 -> // selection
        let id, off = readNullableObject payload 0
        Some (WlDataDeviceEvent.Selection(id))
    | _ -> None

let decodeWlShellSurfaceEvent (payload: ReadOnlySpan<byte>) opcode : WlShellSurfaceEvent option =
    match opcode with
    | 0 -> // ping
        let serial, off = readUint payload 0
        Some (WlShellSurfaceEvent.Ping(serial))
    | 1 -> // configure
        let edges, off = readUint payload 0
        let width, off = readInt payload off
        let height, off = readInt payload off
        Some (WlShellSurfaceEvent.Configure(edges, width, height))
    | 2 -> Some WlShellSurfaceEvent.PopupDone
    | _ -> None

let decodeWlSurfaceEvent (payload: ReadOnlySpan<byte>) opcode : WlSurfaceEvent option =
    match opcode with
    | 0 -> // enter
        let output, off = readObject payload 0
        Some (WlSurfaceEvent.Enter(output))
    | 1 -> // leave
        let output, off = readObject payload 0
        Some (WlSurfaceEvent.Leave(output))
    | 2 -> // preferred_buffer_scale
        let factor, off = readInt payload 0
        Some (WlSurfaceEvent.PreferredBufferScale(factor))
    | 3 -> // preferred_buffer_transform
        let transform, off = readUint payload 0
        Some (WlSurfaceEvent.PreferredBufferTransform(transform))
    | _ -> None

let decodeWlSeatEvent (payload: ReadOnlySpan<byte>) opcode : WlSeatEvent option =
    match opcode with
    | 0 -> // capabilities
        let capabilities, off = readUint payload 0
        Some (WlSeatEvent.Capabilities(capabilities))
    | 1 -> // name
        let name, off = readString payload 0
        Some (WlSeatEvent.Name(name))
    | _ -> None

let decodeWlPointerEvent (payload: ReadOnlySpan<byte>) opcode : WlPointerEvent option =
    match opcode with
    | 0 -> // enter
        let serial, off = readUint payload 0
        let surface, off = readObject payload off
        let surfaceX, off = readInt payload off
        let surfaceY, off = readInt payload off
        Some (WlPointerEvent.Enter(serial, surface, surfaceX, surfaceY))
    | 1 -> // leave
        let serial, off = readUint payload 0
        let surface, off = readObject payload off
        Some (WlPointerEvent.Leave(serial, surface))
    | 2 -> // motion
        let time, off = readUint payload 0
        let surfaceX, off = readInt payload off
        let surfaceY, off = readInt payload off
        Some (WlPointerEvent.Motion(time, surfaceX, surfaceY))
    | 3 -> // button
        let serial, off = readUint payload 0
        let time, off = readUint payload off
        let button, off = readUint payload off
        let state, off = readUint payload off
        Some (WlPointerEvent.Button(serial, time, button, state))
    | 4 -> // axis
        let time, off = readUint payload 0
        let axis, off = readUint payload off
        let value, off = readInt payload off
        Some (WlPointerEvent.Axis(time, axis, value))
    | 5 -> Some WlPointerEvent.Frame
    | 6 -> // axis_source
        let axisSource, off = readUint payload 0
        Some (WlPointerEvent.AxisSource(axisSource))
    | 7 -> // axis_stop
        let time, off = readUint payload 0
        let axis, off = readUint payload off
        Some (WlPointerEvent.AxisStop(time, axis))
    | 8 -> // axis_discrete
        let axis, off = readUint payload 0
        let discrete, off = readInt payload off
        Some (WlPointerEvent.AxisDiscrete(axis, discrete))
    | 9 -> // axis_value120
        let axis, off = readUint payload 0
        let value120, off = readInt payload off
        Some (WlPointerEvent.AxisValue120(axis, value120))
    | 10 -> // axis_relative_direction
        let axis, off = readUint payload 0
        let direction, off = readUint payload off
        Some (WlPointerEvent.AxisRelativeDirection(axis, direction))
    | _ -> None

let decodeWlKeyboardEvent (payload: ReadOnlySpan<byte>) opcode : WlKeyboardEvent option =
    match opcode with
    | 0 -> // keymap
        let format, off = readUint payload 0
        let fd = -1 // fd from ancillary data
        let size, off = readUint payload off
        Some (WlKeyboardEvent.Keymap(format, fd, size))
    | 1 -> // enter
        let serial, off = readUint payload 0
        let surface, off = readObject payload off
        let keys, off = readArray payload off
        Some (WlKeyboardEvent.Enter(serial, surface, keys))
    | 2 -> // leave
        let serial, off = readUint payload 0
        let surface, off = readObject payload off
        Some (WlKeyboardEvent.Leave(serial, surface))
    | 3 -> // key
        let serial, off = readUint payload 0
        let time, off = readUint payload off
        let key, off = readUint payload off
        let state, off = readUint payload off
        Some (WlKeyboardEvent.Key(serial, time, key, state))
    | 4 -> // modifiers
        let serial, off = readUint payload 0
        let modsDepressed, off = readUint payload off
        let modsLatched, off = readUint payload off
        let modsLocked, off = readUint payload off
        let group, off = readUint payload off
        Some (WlKeyboardEvent.Modifiers(serial, modsDepressed, modsLatched, modsLocked, group))
    | 5 -> // repeat_info
        let rate, off = readInt payload 0
        let delay, off = readInt payload off
        Some (WlKeyboardEvent.RepeatInfo(rate, delay))
    | _ -> None

let decodeWlTouchEvent (payload: ReadOnlySpan<byte>) opcode : WlTouchEvent option =
    match opcode with
    | 0 -> // down
        let serial, off = readUint payload 0
        let time, off = readUint payload off
        let surface, off = readObject payload off
        let id, off = readInt payload off
        let x, off = readInt payload off
        let y, off = readInt payload off
        Some (WlTouchEvent.Down(serial, time, surface, id, x, y))
    | 1 -> // up
        let serial, off = readUint payload 0
        let time, off = readUint payload off
        let id, off = readInt payload off
        Some (WlTouchEvent.Up(serial, time, id))
    | 2 -> // motion
        let time, off = readUint payload 0
        let id, off = readInt payload off
        let x, off = readInt payload off
        let y, off = readInt payload off
        Some (WlTouchEvent.Motion(time, id, x, y))
    | 3 -> Some WlTouchEvent.Frame
    | 4 -> Some WlTouchEvent.Cancel
    | 5 -> // shape
        let id, off = readInt payload 0
        let major, off = readInt payload off
        let minor, off = readInt payload off
        Some (WlTouchEvent.Shape(id, major, minor))
    | 6 -> // orientation
        let id, off = readInt payload 0
        let orientation, off = readInt payload off
        Some (WlTouchEvent.Orientation(id, orientation))
    | _ -> None

let decodeWlOutputEvent (payload: ReadOnlySpan<byte>) opcode : WlOutputEvent option =
    match opcode with
    | 0 -> // geometry
        let x, off = readInt payload 0
        let y, off = readInt payload off
        let physicalWidth, off = readInt payload off
        let physicalHeight, off = readInt payload off
        let subpixel, off = readInt payload off
        let make, off = readString payload off
        let model, off = readString payload off
        let transform, off = readInt payload off
        Some (WlOutputEvent.Geometry(x, y, physicalWidth, physicalHeight, subpixel, make, model, transform))
    | 1 -> // mode
        let flags, off = readUint payload 0
        let width, off = readInt payload off
        let height, off = readInt payload off
        let refresh, off = readInt payload off
        Some (WlOutputEvent.Mode(flags, width, height, refresh))
    | 2 -> Some WlOutputEvent.Done
    | 3 -> // scale
        let factor, off = readInt payload 0
        Some (WlOutputEvent.Scale(factor))
    | 4 -> // name
        let name, off = readString payload 0
        Some (WlOutputEvent.Name(name))
    | 5 -> // description
        let description, off = readString payload 0
        Some (WlOutputEvent.Description(description))
    | _ -> None

let decodeXdgWmBaseEvent (payload: ReadOnlySpan<byte>) opcode : XdgWmBaseEvent option =
    match opcode with
    | 0 -> // ping
        let serial, off = readUint payload 0
        Some (XdgWmBaseEvent.Ping(serial))
    | _ -> None

let decodeXdgSurfaceEvent (payload: ReadOnlySpan<byte>) opcode : XdgSurfaceEvent option =
    match opcode with
    | 0 -> // configure
        let serial, off = readUint payload 0
        Some (XdgSurfaceEvent.Configure(serial))
    | _ -> None

let decodeXdgToplevelEvent (payload: ReadOnlySpan<byte>) opcode : XdgToplevelEvent option =
    match opcode with
    | 0 -> // configure
        let width, off = readInt payload 0
        let height, off = readInt payload off
        let states, off = readArray payload off
        Some (XdgToplevelEvent.Configure(width, height, states))
    | 1 -> Some XdgToplevelEvent.Close
    | 2 -> // configure_bounds
        let width, off = readInt payload 0
        let height, off = readInt payload off
        Some (XdgToplevelEvent.ConfigureBounds(width, height))
    | 3 -> // wm_capabilities
        let capabilities, off = readArray payload 0
        Some (XdgToplevelEvent.WmCapabilities(capabilities))
    | _ -> None

let decodeXdgPopupEvent (payload: ReadOnlySpan<byte>) opcode : XdgPopupEvent option =
    match opcode with
    | 0 -> // configure
        let x, off = readInt payload 0
        let y, off = readInt payload off
        let width, off = readInt payload off
        let height, off = readInt payload off
        Some (XdgPopupEvent.Configure(x, y, width, height))
    | 1 -> Some XdgPopupEvent.PopupDone
    | 2 -> // repositioned
        let token, off = readUint payload 0
        Some (XdgPopupEvent.Repositioned(token))
    | _ -> None

let decodeZwpPrimarySelectionDeviceV1Event (payload: ReadOnlySpan<byte>) opcode : ZwpPrimarySelectionDeviceV1Event option =
    match opcode with
    | 0 -> // data_offer
        let offer, off = readNewId payload 0
        Some (ZwpPrimarySelectionDeviceV1Event.DataOffer(offer))
    | 1 -> // selection
        let id, off = readNullableObject payload 0
        Some (ZwpPrimarySelectionDeviceV1Event.Selection(id))
    | _ -> None

let decodeZwpPrimarySelectionOfferV1Event (payload: ReadOnlySpan<byte>) opcode : ZwpPrimarySelectionOfferV1Event option =
    match opcode with
    | 0 -> // offer
        let mimeType, off = readString payload 0
        Some (ZwpPrimarySelectionOfferV1Event.Offer(mimeType))
    | _ -> None

let decodeZwpPrimarySelectionSourceV1Event (payload: ReadOnlySpan<byte>) opcode : ZwpPrimarySelectionSourceV1Event option =
    match opcode with
    | 0 -> // send
        let mimeType, off = readString payload 0
        let fd = -1 // fd from ancillary data
        Some (ZwpPrimarySelectionSourceV1Event.Send(mimeType, fd))
    | 1 -> Some ZwpPrimarySelectionSourceV1Event.Cancelled
    | _ -> None

let decodeZwlrForeignToplevelManagerV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrForeignToplevelManagerV1Event option =
    match opcode with
    | 0 -> // toplevel
        let toplevel, off = readNewId payload 0
        Some (ZwlrForeignToplevelManagerV1Event.Toplevel(toplevel))
    | 1 -> Some ZwlrForeignToplevelManagerV1Event.Finished
    | _ -> None

let decodeZwlrForeignToplevelHandleV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrForeignToplevelHandleV1Event option =
    match opcode with
    | 0 -> // title
        let title, off = readString payload 0
        Some (ZwlrForeignToplevelHandleV1Event.Title(title))
    | 1 -> // app_id
        let appId, off = readString payload 0
        Some (ZwlrForeignToplevelHandleV1Event.AppId(appId))
    | 2 -> // output_enter
        let output, off = readObject payload 0
        Some (ZwlrForeignToplevelHandleV1Event.OutputEnter(output))
    | 3 -> // output_leave
        let output, off = readObject payload 0
        Some (ZwlrForeignToplevelHandleV1Event.OutputLeave(output))
    | 4 -> // state
        let state, off = readArray payload 0
        Some (ZwlrForeignToplevelHandleV1Event.State(state))
    | 5 -> Some ZwlrForeignToplevelHandleV1Event.Done
    | 6 -> Some ZwlrForeignToplevelHandleV1Event.Closed
    | 7 -> // parent
        let parent, off = readNullableObject payload 0
        Some (ZwlrForeignToplevelHandleV1Event.Parent(parent))
    | _ -> None

let decodeZwpTextInputV3Event (payload: ReadOnlySpan<byte>) opcode : ZwpTextInputV3Event option =
    match opcode with
    | 0 -> // enter
        let surface, off = readObject payload 0
        Some (ZwpTextInputV3Event.Enter(surface))
    | 1 -> // leave
        let surface, off = readObject payload 0
        Some (ZwpTextInputV3Event.Leave(surface))
    | 2 -> // preedit_string
        let text, off = readNullableString payload 0
        let cursorBegin, off = readInt payload off
        let cursorEnd, off = readInt payload off
        Some (ZwpTextInputV3Event.PreeditString(text, cursorBegin, cursorEnd))
    | 3 -> // commit_string
        let text, off = readNullableString payload 0
        Some (ZwpTextInputV3Event.CommitString(text))
    | 4 -> // delete_surrounding_text
        let beforeLength, off = readUint payload 0
        let afterLength, off = readUint payload off
        Some (ZwpTextInputV3Event.DeleteSurroundingText(beforeLength, afterLength))
    | 5 -> // done
        let serial, off = readUint payload 0
        Some (ZwpTextInputV3Event.Done(serial))
    | _ -> None

let decodeZwpInputMethodV2Event (payload: ReadOnlySpan<byte>) opcode : ZwpInputMethodV2Event option =
    match opcode with
    | 0 -> Some ZwpInputMethodV2Event.Activate
    | 1 -> Some ZwpInputMethodV2Event.Deactivate
    | 2 -> // surrounding_text
        let text, off = readString payload 0
        let cursor, off = readUint payload off
        let anchor, off = readUint payload off
        Some (ZwpInputMethodV2Event.SurroundingText(text, cursor, anchor))
    | 3 -> // text_change_cause
        let cause, off = readUint payload 0
        Some (ZwpInputMethodV2Event.TextChangeCause(cause))
    | 4 -> // content_type
        let hint, off = readUint payload 0
        let purpose, off = readUint payload off
        Some (ZwpInputMethodV2Event.ContentType(hint, purpose))
    | 5 -> Some ZwpInputMethodV2Event.Done
    | 6 -> Some ZwpInputMethodV2Event.Unavailable
    | _ -> None

let decodeZwpInputPopupSurfaceV2Event (payload: ReadOnlySpan<byte>) opcode : ZwpInputPopupSurfaceV2Event option =
    match opcode with
    | 0 -> // text_input_rectangle
        let x, off = readInt payload 0
        let y, off = readInt payload off
        let width, off = readInt payload off
        let height, off = readInt payload off
        Some (ZwpInputPopupSurfaceV2Event.TextInputRectangle(x, y, width, height))
    | _ -> None

let decodeZwpInputMethodKeyboardGrabV2Event (payload: ReadOnlySpan<byte>) opcode : ZwpInputMethodKeyboardGrabV2Event option =
    match opcode with
    | 0 -> // keymap
        let format, off = readUint payload 0
        let fd = -1 // fd from ancillary data
        let size, off = readUint payload off
        Some (ZwpInputMethodKeyboardGrabV2Event.Keymap(format, fd, size))
    | 1 -> // key
        let serial, off = readUint payload 0
        let time, off = readUint payload off
        let key, off = readUint payload off
        let state, off = readUint payload off
        Some (ZwpInputMethodKeyboardGrabV2Event.Key(serial, time, key, state))
    | 2 -> // modifiers
        let serial, off = readUint payload 0
        let modsDepressed, off = readUint payload off
        let modsLatched, off = readUint payload off
        let modsLocked, off = readUint payload off
        let group, off = readUint payload off
        Some (ZwpInputMethodKeyboardGrabV2Event.Modifiers(serial, modsDepressed, modsLatched, modsLocked, group))
    | 3 -> // repeat_info
        let rate, off = readInt payload 0
        let delay, off = readInt payload off
        Some (ZwpInputMethodKeyboardGrabV2Event.RepeatInfo(rate, delay))
    | _ -> None

let decodeZwlrOutputManagerV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrOutputManagerV1Event option =
    match opcode with
    | 0 -> // head
        let head, off = readNewId payload 0
        Some (ZwlrOutputManagerV1Event.Head(head))
    | 1 -> // done
        let serial, off = readUint payload 0
        Some (ZwlrOutputManagerV1Event.Done(serial))
    | 2 -> Some ZwlrOutputManagerV1Event.Finished
    | _ -> None

let decodeZwlrOutputHeadV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrOutputHeadV1Event option =
    match opcode with
    | 0 -> // name
        let name, off = readString payload 0
        Some (ZwlrOutputHeadV1Event.Name(name))
    | 1 -> // description
        let description, off = readString payload 0
        Some (ZwlrOutputHeadV1Event.Description(description))
    | 2 -> // physical_size
        let width, off = readInt payload 0
        let height, off = readInt payload off
        Some (ZwlrOutputHeadV1Event.PhysicalSize(width, height))
    | 3 -> // mode
        let mode, off = readNewId payload 0
        Some (ZwlrOutputHeadV1Event.Mode(mode))
    | 4 -> // enabled
        let enabled, off = readInt payload 0
        Some (ZwlrOutputHeadV1Event.Enabled(enabled))
    | 5 -> // current_mode
        let mode, off = readObject payload 0
        Some (ZwlrOutputHeadV1Event.CurrentMode(mode))
    | 6 -> // position
        let x, off = readInt payload 0
        let y, off = readInt payload off
        Some (ZwlrOutputHeadV1Event.Position(x, y))
    | 7 -> // transform
        let transform, off = readInt payload 0
        Some (ZwlrOutputHeadV1Event.Transform(transform))
    | 8 -> // scale
        let scale, off = readInt payload 0
        Some (ZwlrOutputHeadV1Event.Scale(scale))
    | 9 -> Some ZwlrOutputHeadV1Event.Finished
    | 10 -> // make
        let make, off = readString payload 0
        Some (ZwlrOutputHeadV1Event.Make(make))
    | 11 -> // model
        let model, off = readString payload 0
        Some (ZwlrOutputHeadV1Event.Model(model))
    | 12 -> // serial_number
        let serialNumber, off = readString payload 0
        Some (ZwlrOutputHeadV1Event.SerialNumber(serialNumber))
    | 13 -> // adaptive_sync
        let state, off = readUint payload 0
        Some (ZwlrOutputHeadV1Event.AdaptiveSync(state))
    | _ -> None

let decodeZwlrOutputModeV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrOutputModeV1Event option =
    match opcode with
    | 0 -> // size
        let width, off = readInt payload 0
        let height, off = readInt payload off
        Some (ZwlrOutputModeV1Event.Size(width, height))
    | 1 -> // refresh
        let refresh, off = readInt payload 0
        Some (ZwlrOutputModeV1Event.Refresh(refresh))
    | 2 -> Some ZwlrOutputModeV1Event.Preferred
    | 3 -> Some ZwlrOutputModeV1Event.Finished
    | _ -> None

let decodeZwlrOutputConfigurationV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrOutputConfigurationV1Event option =
    match opcode with
    | 0 -> Some ZwlrOutputConfigurationV1Event.Succeeded
    | 1 -> Some ZwlrOutputConfigurationV1Event.Failed
    | 2 -> Some ZwlrOutputConfigurationV1Event.Cancelled
    | _ -> None

let decodeZwlrDataControlDeviceV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrDataControlDeviceV1Event option =
    match opcode with
    | 0 -> // data_offer
        let id, off = readNewId payload 0
        Some (ZwlrDataControlDeviceV1Event.DataOffer(id))
    | 1 -> // selection
        let id, off = readNullableObject payload 0
        Some (ZwlrDataControlDeviceV1Event.Selection(id))
    | 2 -> Some ZwlrDataControlDeviceV1Event.Finished
    | 3 -> // primary_selection
        let id, off = readNullableObject payload 0
        Some (ZwlrDataControlDeviceV1Event.PrimarySelection(id))
    | _ -> None

let decodeZwlrDataControlSourceV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrDataControlSourceV1Event option =
    match opcode with
    | 0 -> // send
        let mimeType, off = readString payload 0
        let fd = -1 // fd from ancillary data
        Some (ZwlrDataControlSourceV1Event.Send(mimeType, fd))
    | 1 -> Some ZwlrDataControlSourceV1Event.Cancelled
    | _ -> None

let decodeZwlrDataControlOfferV1Event (payload: ReadOnlySpan<byte>) opcode : ZwlrDataControlOfferV1Event option =
    match opcode with
    | 0 -> // offer
        let mimeType, off = readString payload 0
        Some (ZwlrDataControlOfferV1Event.Offer(mimeType))
    | _ -> None

let decodeExtIdleNotificationV1Event (payload: ReadOnlySpan<byte>) opcode : ExtIdleNotificationV1Event option =
    match opcode with
    | 0 -> Some ExtIdleNotificationV1Event.Idled
    | 1 -> Some ExtIdleNotificationV1Event.Resumed
    | _ -> None

let decodeExtSessionLockV1Event (payload: ReadOnlySpan<byte>) opcode : ExtSessionLockV1Event option =
    match opcode with
    | 0 -> Some ExtSessionLockV1Event.Locked
    | 1 -> Some ExtSessionLockV1Event.Finished
    | _ -> None

let decodeExtSessionLockSurfaceV1Event (payload: ReadOnlySpan<byte>) opcode : ExtSessionLockSurfaceV1Event option =
    match opcode with
    | 0 -> // configure
        let serial, off = readUint payload 0
        let width, off = readUint payload off
        let height, off = readUint payload off
        Some (ExtSessionLockSurfaceV1Event.Configure(serial, width, height))
    | _ -> None

let decodeZxdgToplevelDecorationV1Event (payload: ReadOnlySpan<byte>) opcode : ZxdgToplevelDecorationV1Event option =
    match opcode with
    | 0 -> // configure
        let mode, off = readUint payload 0
        Some (ZxdgToplevelDecorationV1Event.Configure(mode))
    | _ -> None

