namespace Rbt.Platform

open System
open System.Runtime.InteropServices

/// Minimal libxkbcommon binding: turns a compositor-supplied keymap (delivered over the
/// wl_keyboard.keymap fd) plus the running modifier state into real X11 keysyms. Without this
/// the client would guess a fixed US layout and mishandle remaps (e.g. CapsLock→Ctrl), other
/// layouts, and dead keys.
module Xkb =
    [<Literal>]
    let private Lib = "libxkbcommon.so.0"

    // context flags 0, keymap format TEXT_V1 = 1, compile flags 0
    [<DllImport(Lib)>] extern nativeint xkb_context_new(int flags)
    [<DllImport(Lib)>] extern void xkb_context_unref(nativeint ctx)
    [<DllImport(Lib, CharSet = CharSet.Ansi)>]
    extern nativeint xkb_keymap_new_from_string(nativeint ctx, nativeint string_, int format, int flags)
    [<DllImport(Lib)>] extern void xkb_keymap_unref(nativeint keymap)
    [<DllImport(Lib)>] extern nativeint xkb_state_new(nativeint keymap)
    [<DllImport(Lib)>] extern void xkb_state_unref(nativeint state)
    [<DllImport(Lib)>]
    extern int xkb_state_update_mask(nativeint state, uint32 depressed, uint32 latched, uint32 locked,
                                     uint32 depressedLayout, uint32 latchedLayout, uint32 lockedLayout)
    [<DllImport(Lib)>] extern uint32 xkb_state_key_get_one_sym(nativeint state, uint32 key)
    [<DllImport(Lib)>] extern int xkb_keymap_key_repeats(nativeint keymap, uint32 key)
    [<DllImport(Lib, CharSet = CharSet.Ansi)>]
    extern int xkb_state_mod_name_is_active(nativeint state, string name, int componentType)
    [<DllImport(Lib)>]
    extern int xkb_state_key_get_utf8(nativeint state, uint32 key, nativeint buffer, unativeint size)

    /// Owns the xkb context/keymap/state for one keyboard. Rebuilt whenever the compositor
    /// sends a new keymap; updated on every wl_keyboard.modifiers event.
    type Keyboard() =
        let ctx = xkb_context_new 0
        let mutable keymap = 0n
        let mutable state = 0n

        member _.HasKeymap = state <> 0n

        /// Load a keymap from its text (the mmap'd, NUL-terminated fd contents).
        member _.LoadKeymap(text: nativeint) =
            if state <> 0n then xkb_state_unref state; state <- 0n
            if keymap <> 0n then xkb_keymap_unref keymap; keymap <- 0n
            if ctx <> 0n && text <> 0n then
                keymap <- xkb_keymap_new_from_string(ctx, text, 1, 0)
                if keymap <> 0n then state <- xkb_state_new keymap

        /// Feed the authoritative modifier/group state from wl_keyboard.modifiers.
        member _.UpdateMask(depressed, latched, locked, group) =
            if state <> 0n then
                xkb_state_update_mask(state, depressed, latched, locked, 0u, 0u, group) |> ignore

        /// The keysym for an evdev keycode (already +8) in the current state, or 0 if no keymap.
        member _.KeysymOf(keycode: uint32) =
            if state = 0n then 0u else xkb_state_key_get_one_sym(state, keycode)

        member _.Repeats(keycode: uint32) =
            keymap <> 0n && xkb_keymap_key_repeats(keymap, keycode) <> 0

        member _.Clear() =
            if state <> 0n then xkb_state_unref state; state <- 0n
            if keymap <> 0n then xkb_keymap_unref keymap; keymap <- 0n

        /// Whether a named modifier is effectively active in the current state — the authoritative
        /// source (fed by wl_keyboard.modifiers), which is how toolkits track Shift/Ctrl/Alt.
        member _.ModActive(name: string) =
            // XKB_STATE_MODS_EFFECTIVE = 1 <<< 3
            state <> 0n && xkb_state_mod_name_is_active(state, name, 8) > 0
        member this.ShiftActive = this.ModActive "Shift"       // XKB_MOD_NAME_SHIFT
        member this.CtrlActive  = this.ModActive "Control"     // XKB_MOD_NAME_CTRL
        member this.AltActive   = this.ModActive "Mod1"        // XKB_MOD_NAME_ALT

        /// The UTF-8 text a key produces in the current state ("" for non-printing keys).
        member _.Utf8Of(keycode: uint32) =
            if state = 0n then "" else
            let cap = 8
            let buf = Marshal.AllocHGlobal cap
            try
                let n = xkb_state_key_get_utf8(state, keycode, buf, unativeint cap)
                if n <= 0 then "" else Marshal.PtrToStringUTF8(buf, n)
            finally Marshal.FreeHGlobal buf

        member _.Dispose() =
            if state <> 0n then xkb_state_unref state; state <- 0n
            if keymap <> 0n then xkb_keymap_unref keymap; keymap <- 0n
            if ctx <> 0n then xkb_context_unref ctx

    /// X11 keysyms for the modifier keys, so the host can track shift/ctrl/alt regardless of
    /// which physical key (or remap) produced them.
    let isShift (sym: uint32) = sym = 0xffe1u || sym = 0xffe2u
    let isCtrl  (sym: uint32) = sym = 0xffe3u || sym = 0xffe4u
    let isAlt   (sym: uint32) = sym = 0xffe9u || sym = 0xffeau || sym = 0xff7eu  // Alt_L/R, ISO_Level3_Shift-ish
    let isModifierSym (sym: uint32) =
        (sym >= 0xffe1u && sym <= 0xffeeu) || sym = 0xff7eu
