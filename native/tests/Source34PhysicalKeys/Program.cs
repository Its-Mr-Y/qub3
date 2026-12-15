using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Qub3.Native;
using UnityEngine.InputSystem;

static class PhysicalKeys
{
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
    static void Main()
    {
        // Independent DOM → installed InputSystem Key enum observations. Each case
        // must be a distinct physical key, especially the old RightArrow fallback.
        var expected = new (string code, Key key)[] {
            ("KeyA", Key.A), ("KeyZ", Key.Z), ("Digit0", Key.Digit0), ("Digit9", Key.Digit9),
            ("Mouse0", Key.None), ("Mouse4", Key.None), ("Backquote", Key.Backquote),
            ("Minus", Key.Minus), ("Equal", Key.Equals), ("BracketLeft", Key.LeftBracket),
            ("BracketRight", Key.RightBracket), ("Backslash", Key.Backslash),
            ("Semicolon", Key.Semicolon), ("Quote", Key.Quote), ("Comma", Key.Comma),
            ("Period", Key.Period), ("Slash", Key.Slash), ("Space", Key.Space),
            ("ControlLeft", Key.LeftCtrl), ("ControlRight", Key.RightCtrl),
            ("ShiftLeft", Key.LeftShift), ("ShiftRight", Key.RightShift),
            ("AltLeft", Key.LeftAlt), ("AltRight", Key.RightAlt),
            ("MetaLeft", Key.LeftMeta), ("MetaRight", Key.RightMeta),
            ("ContextMenu", Key.ContextMenu), ("Escape", Key.Escape), ("Enter", Key.Enter),
            ("Tab", Key.Tab), ("ArrowLeft", Key.LeftArrow), ("ArrowRight", Key.RightArrow),
            ("ArrowUp", Key.UpArrow), ("ArrowDown", Key.DownArrow),
            ("Backspace", Key.Backspace), ("Delete", Key.Delete),
            ("Insert", Key.Insert), ("Home", Key.Home), ("End", Key.End),
            ("PageUp", Key.PageUp), ("PageDown", Key.PageDown),
            ("CapsLock", Key.CapsLock), ("NumLock", Key.NumLock),
            ("ScrollLock", Key.ScrollLock), ("PrintScreen", Key.PrintScreen),
            ("Pause", Key.Pause), ("Numpad0", Key.Numpad0),
            ("Numpad9", Key.Numpad9), ("NumpadEnter", Key.NumpadEnter),
            ("NumpadDivide", Key.NumpadDivide), ("NumpadMultiply", Key.NumpadMultiply),
            ("NumpadAdd", Key.NumpadPlus), ("NumpadSubtract", Key.NumpadMinus),
            ("NumpadDecimal", Key.NumpadPeriod), ("NumpadEqual", Key.NumpadEquals),
            ("F1", Key.F1), ("F12", Key.F12)
        };
        var mapping = new Dictionary<string, Key>(StringComparer.Ordinal);
        var reverse = new Dictionary<Key, string>();
        foreach (var item in NativeInputOptions.KeyboardCodes)
        {
            Require(Enum.TryParse(item.UnityKey, false, out Key key) && Enum.IsDefined(typeof(Key), key) && key != Key.None,
                "invalid installed Key enum " + item.Code + " -> " + item.UnityKey);
            Require(mapping.TryAdd(item.Code, key) && reverse.TryAdd(key, item.Code), "duplicate physical key " + item.Code);
        }
        var codes = NativeInputOptions.PhysicalCodes;
        Require(codes.Count == mapping.Count + 5 && codes.Count == codes.Distinct().Count(), "release set matches keyboard + mouse set");
        foreach (string code in codes) Require(NativeInputOptions.ValidKey(code) && (mapping.ContainsKey(code) || code == "Mouse0" || code == "Mouse1" || code == "Mouse2" || code == "Mouse3" || code == "Mouse4"), "validation/release set differs " + code);
        foreach (string code in mapping.Keys) Require(codes.Contains(code), "capture code absent from release enumeration: " + code);
        foreach (var (code, key) in expected) {
            Require(NativeInputOptions.ValidKey(code), "missing supported DOM key " + code);
            if (key != Key.None) Require(mapping[code] == key && reverse[key] == code, "wrong physical key " + code);
        }
        Require(reverse[Key.RightArrow] == "ArrowRight", "old unknown→RightArrow alias");
        foreach (string invalid in new[] { null, "Key[", "Key1", "KeyAA", "DigitA", "Digit12", "Mouse5", "Mouse-1", "Mouse00", "Mouse1e0", "F13", "NumpadUnknown", "IntlBackslash", "OEM1", "MediaPlayPause", "AltGraph", "keyA", " NumpadEnter", "" + '\0' })
            Require(!NativeInputOptions.ValidKey(invalid) && NativeInputOptions.KeyLabel(invalid) == "Unknown key", "malformed input accepted: " + invalid);
        Require(NativeInputOptions.ValidKey("") && NativeInputOptions.KeyLabel("") == "Unbound", "empty is unbound");
        Require(NativeInputOptions.KeyLabel("Mouse4") == "Mouse 5" && NativeInputOptions.KeyLabel("NumpadEnter") == "Numpad Enter", "safe labels");
        var options = new NativeInputOptions();
        int fire = options.Index("fire1"), repair = options.Index("repair"), mode = options.Index("mode");
        string originalFire = options.Key(fire), originalRepair = options.Key(repair);
        foreach (string code in new[] { "Backspace", "Home", "F1", "NumpadEnter", "NumpadAdd", "Minus", "MetaRight" }) {
            options.SetKey(repair, code); options.SetKey(mode, code);
            Require(options.Key(repair) == "" && options.Key(mode) == code, "duplicate clear " + code);
            var saved = new Dictionary<string, string>(); options.Save((k,v) => saved[k] = v);
            var json = JsonSerializer.Serialize(saved);
            var roundTrip = JsonSerializer.Deserialize<Dictionary<string,string>>(json);
            var loaded = new NativeInputOptions(); loaded.Load(k => roundTrip.TryGetValue(k, out string value) ? value : null);
            Require(loaded.Key(mode) == code && loaded.Key(repair) == "" && loaded.Key(fire) == originalFire,
                "JSON roundtrip or other binding changed " + code);
        }
        options.SetKey(mode, "NumpadEnter");
        foreach (string invalid in new[] { null, "Mouse5", "Key[", "NumpadUnknown", "F13", "IntlBackslash" }) {
            options.SetKey(mode, invalid);
            Require(options.Key(mode) == "NumpadEnter", "invalid set modified binding");
        }
        options.SetKey(-1, "F1"); options.SetKey(options.Index("menu") + 1, "F1");
        Require(options.Key(mode) == "NumpadEnter", "invalid action changed binding");
        options.Reset(); Require(options.Key(fire) == originalFire && options.Key(repair) == originalRepair && options.Key(mode) == "KeyT", "defaults/reset changed");
        Console.WriteLine($"Source34 actual Core + installed Key enum + JSON / duplicate / malformed / release-set PASS: {mapping.Count} keyboard, {codes.Count} physical, {expected.Length} independent examples");
    }
}
