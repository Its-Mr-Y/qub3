using System;
using Qub3.Native;
using Qub3.UnityClient;

// Synthetic edge inputs and IMGUI measurements, not a player or a device test.
class Button { public bool wasPressedThisFrame, isPressed; public string keyCode; }
class Keyboard
{
    public Button upArrowKey = new(), downArrowKey = new(), leftArrowKey = new(), rightArrowKey = new(),
        eKey = new(), qKey = new(), enterKey = new(), numpadEnterKey = new(), escapeKey = new(),
        ctrlKey = new(), fKey = new();
    public Button[] allKeys = Array.Empty<Button>();
}
class Gamepad
{
    public Button leftShoulder = new(), rightShoulder = new(), buttonSouth = new(), buttonEast = new(), selectButton = new();
    public bool[] buttons = new bool[17];
}
class Time { public const int frameCount = 5; }
class Mouse
{
    public static Mouse current = new();
    public Button leftButton = new(), middleButton = new(), rightButton = new(), backButton = new(), forwardButton = new();
}
class NativeFlightInput
{
    public static bool[] PadButtons(Gamepad pad) => (bool[])pad?.buttons.Clone();
    public static string CaptureCode(string code) => code;
}
struct Rect { public float yMin, yMax, height; public (float, float) size => (320, height); }
class PlayerPrefs { public static void Save() {} }
class Sink { public void Write(string key, string value) {} }
struct Vector2 { public float y; public static Vector2 zero => default; }
class Mathf
{
    public static float Max(float a, float b) => Math.Max(a, b);
    public static float Min(float a, float b) => Math.Min(a, b);
}
class GUIUtility { public static int keyboardControl; }
class CockpitInstruments { public static bool HighContrast; }
class NativeHUD { public static bool ShowFps; }
class Soundtrack
{
    public bool Shuffle;
    public void SetShuffle(bool value) => Shuffle = value;
    public void RequestNext() { }
}
partial class Panel
{
    public bool Open { get; private set; } = true;
    readonly NativeSettings Model = new();
    readonly NativeInputOptions Input = new();
    Soundtrack audio;
    int writes;
    readonly Sink store = new();
    readonly Action OnInputChanged;
    Panel() => OnInputChanged = () => writes++;
    void Changed(bool windowChanged = false, bool frameChanged = false) => writes++;
    void StepResolution(int direction) => writes++;

    static int failures;
    static void Check(bool ok, string task)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + task);
        if (!ok) failures++;
    }
    static int Main()
    {
        FlatSmokeLayout = false;
        var p = new Panel();
        foreach (var tab in new[] { 0, 1, 2, 3, 1 })
        {
            p.SetTab(tab);
            int[] rows = p.Order();
            bool walk = rows.Length == (tab switch { 0 => 63, 1 => p.audio == null ? 7 : 9, 2 => 28, _ => 10 });
            p.MenuPad = new(false, true, false, false);
            foreach (int row in rows) { walk &= p.SelectedIndex == row; p.Navigate(null, null); }
            Check(walk && p.SelectedIndex == rows[0], $"tab {tab}: cycle {rows.Length} rows including Close");
            if (tab == 1) p.audio = new();
        }
        p = new Panel { selected = 20 };
        p.Navigate(new Keyboard { ctrlKey = { isPressed = true }, fKey = { wasPressedThisFrame = true } }, null);
        Check(p.focusSearch && p.revealSelection && p.writes == 0, "Ctrl+F requests focus without changing a setting");
        GUIUtility.keyboardControl = 12;
        p.Navigate(null, new Gamepad { rightShoulder = { wasPressedThisFrame = true } });
        p.FlushFocus();
        Check(!p.focusSearch && !p.searchFocused && GUIUtility.keyboardControl == 0 && p.Tab == 1,
            "switching tabs clears pending search and IMGUI focus");
        p = new Panel { selected = 20, MenuPad = new(false, false, false, true) };
        p.Navigate(null, new Gamepad { buttonEast = { wasPressedThisFrame = true } });
        Check(!p.Open && p.writes == 0, "Back beats stick repeat without saving");
        p = new Panel { selected = 18 };
        p.Navigate(new Keyboard { escapeKey = { wasPressedThisFrame = true }, enterKey = { wasPressedThisFrame = true } }, null);
        Check(!p.Open && p.writes == 0, "Escape beats simultaneous Reset");
        p = new Panel { selected = 18, searchFocused = true, appliedQuery = "no matches here" };
        p.Navigate(null, new Gamepad { buttonSouth = { wasPressedThisFrame = true } });
        Check(p.writes == 0 && p.searchFocused, "empty search does not activate stale Reset");
        p = new Panel { selected = 20, searchFocused = true, appliedQuery = "repair" };
        p.Navigate(new Keyboard { eKey = { wasPressedThisFrame = true }, rightArrowKey = { wasPressedThisFrame = true } }, null);
        Check(p.Tab == 0 && p.SelectedIndex == 20 && p.writes == 0, "text editing owns letters and cursor keys");
        p.Navigate(new Keyboard { downArrowKey = { wasPressedThisFrame = true } }, null);
        Check(p.SelectedIndex == 51 && !p.searchFocused && p.revealSelection, "Down goes directly to filtered Repair kit");
        p = new Panel { selected = 51, appliedQuery = "repair" };
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        p.Navigate(null, new Gamepad { buttonEast = { wasPressedThisFrame = true } });
        Check(p.Open && !p.Capturing && p.writes == 0, "controller Back exits keyboard capture only");
        p = new Panel { selected = 51, appliedQuery = "repair" };
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        p.Navigate(new Keyboard { allKeys = new[] { new Button { wasPressedThisFrame = true, keyCode = "KeyZ" } } }, null);
        Check(!p.Capturing && p.Input.Key(12) == "KeyZ" && p.writes == 1, "new key immediately after Enter is accepted once");
        p = new Panel { selected = 27, appliedQuery = "Left mouse", bindingQuery = "Left mouse" };
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        p.Navigate(null, null);
        p.Navigate(new Keyboard { allKeys = new[] { new Button { wasPressedThisFrame = true, keyCode = "KeyZ" } } }, null);
        Check(p.Input.Key(0) == "KeyZ" && p.bindingQuery == "" && p.appliedQuery == "Left mouse" && p.revealSelection,
            "incompatible filter removed after rebind, without mutating current layout");
        p = new Panel { selected = 27 };
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        Mouse.current.rightButton.wasPressedThisFrame = true;
        p.Navigate(null, null);
        Mouse.current = new();
        Check(!p.Capturing && p.capturedMouseFrame == Time.frameCount && p.Input.Key(0) == "Mouse2",
            "mouse binding marks same frame for IMGUI click suppression");
        p = new Panel { selected = 52 };
        p.controllerReference = p.ControllerReference();
        var pad = new Gamepad { buttonSouth = { wasPressedThisFrame = true } };
        pad.buttons[0] = true;
        p.Navigate(null, pad);
        p.Navigate(null, pad);
        p.Navigate(null, new Gamepad());
        pad = new Gamepad { buttonEast = { wasPressedThisFrame = true } };
        pad.buttons[1] = true;
        p.Navigate(null, pad);
        p.Navigate(null, new Gamepad());
        Check(p.Input.Pad(12) == "1" && p.Open && !p.Capturing, "pad capture waits for A release; B remains bindable");
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, new Gamepad());
        p.Navigate(null, new Gamepad { buttonEast = { wasPressedThisFrame = true }, selectButton = { isPressed = true } });
        Check(!p.Capturing && p.Open && p.writes == 1 && p.Input.Pad(12) == "1", "View+B cancels pad capture without saving");
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, new Gamepad());
        pad = new Gamepad();
        pad.buttons[9] = true;
        p.Navigate(null, pad);
        p.Navigate(null, new Gamepad());
        Check(p.bindingMessage != null && !p.Capturing && p.Input.Pad(12) == "1" && p.writes == 1, "Menu reservation preserved");
        Check(p.controllerReference == null, "rebind invalidates cached reference");
        p.Input.PadSwap = true;
        string labels = string.Join(" ", p.ControllerReference());
        Check(labels.Contains("Left = Steer") && labels.Contains("Repair: B") && labels.Contains("A / Unbound"),
            "swapped sticks, new binding and displaced binding in controller reference");
        p.pendingTab = 2;
        p.ClosePanel();
        Check(!p.Open && p.pendingTab == -1 && !p.Capturing, "close clears pending tab and capture state");
        p = new Panel { selected = 99, contentOrigin = default, measuredViewport = true, measuredSelection = true, revealSelection = true,
            selectedRect = new Rect { yMin = 400, yMax = 440 }, viewport = new Rect { height = 120 } };
        p.KeepSelectionVisible();
        Check(!p.SelectedVisible && p.scroll.y == 320, "short viewport schedules scroll, not visible until repaint");
        p.KeepSelectionVisible();
        Check(p.SelectedVisible, "repaint verifies actual scroll position");
        p.scroll.y = 0;
        p.KeepSelectionVisible();
        Check(!p.SelectedVisible && p.scroll.y == 0, "manual scroll is not overridden");
        p.MeasureViewport(new Rect { height = 84 });
        Check(p.scroll.y == 356, "viewport shrink reveals selected row without another input");
        p.searchFocused = p.revealSelection = true;
        p.scroll.y = 0;
        p.MeasureViewport(new Rect { height = 140 });
        Check(p.scroll.y <= 400 && p.scroll.y + 140 >= 510, "search reveal leaves space for first result");
        p = new Panel { selected = 18, measuredSelection = true, selectedRect = new Rect { yMin = 400, yMax = 440 } };
        p.MeasureViewport(new Rect { height = 120 });
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        Check(p.revealSelection && p.writes == 0, "first Confirm reveals a scrolled-away Reset without activating it");
        p.KeepSelectionVisible();
        p.KeepSelectionVisible();
        p.Navigate(new Keyboard { enterKey = { wasPressedThisFrame = true } }, null);
        Check(p.SelectedVisible && p.writes == 1, "visible Reset still activates once");
        p = new Panel { selected = 79, MenuPad = new(false, true, false, false) };
        p.Navigate(null, new Gamepad { buttonSouth = { wasPressedThisFrame = true } });
        Check(p.SelectedIndex == 18 && p.writes == 0, "same-frame stick movement and Confirm never fire a new Reset");
        return failures;
    }
}
