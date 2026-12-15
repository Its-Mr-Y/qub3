using System;
using System.Collections.Generic;

// The row registration and dispatch bodies are copied by extract-host.cjs from the installed NativeApp sources.
public partial class MenuProbe
{
    struct MenuRow { public string Id; public Action Activate; }
    readonly List<MenuRow> menuRows = new List<MenuRow>();
    public bool menuFocusRequested, menuClearFocus, menuTextFocused, hostFailed, busy, menu = true;
    public int selected, opened, workshopOpened, reconnects, resets;
    public string selectedRowId;
    public FakeOuting firstOuting = new FakeOuting();
    public FakeGame game = new FakeGame();
    public FakeSession session = new FakeSession { Connected = true };
    public FakeKeyboard k = new FakeKeyboard();
    public FakePad pad = new FakePad();
    public FakeMenuPad MenuPad = new FakeMenuPad();
    public FakeSettings settings = new FakeSettings();
    public NativeAccountUI accounts = new NativeAccountUI();
    public void CloseMenu() { menu = false; ResetInput(); }
    public void ResetInput() { resets++; }
    public void Reconnect() { reconnects++; }
    public void OpenJourneyWorkshop() { workshopOpened++; }
    public void OpenFeedback() { opened++; resets++; }
    void MenuRowButton(string id, string caption, object style, bool enabled, Action activate)
    {
        if (enabled) menuRows.Add(new MenuRow { Id = id, Activate = activate });
    }
    public void Dispatch(bool up, bool down)
    {
        menuRows.Clear();
        MenuRowButton("resume", "Resume", NativeMenuSkin.Primary, true, () => { menu = false; ResetInput(); });
        MenuRowButton("reconnect", "Reconnect", NativeMenuSkin.Link, true, Reconnect);
        MenuRowButton("settings", "Settings", NativeMenuSkin.Link, true, () => { settings.OpenPanel(); ResetInput(); });
        ExtractedMenuRows();
        if (up) k.upArrowKey.wasPressedThisFrame = true;
        if (down) k.downArrowKey.wasPressedThisFrame = true;
        ExtractedMenuDispatch();
    }
    partial void ExtractedMenuRows();
    partial void ExtractedMenuDispatch();
}
public class FakeOuting { public bool Workshop; public bool WorkshopAction(FakeGame game) => Workshop; }
public class FakeSettings { public bool Open; public void OpenPanel(){Open=true;} }
public static class NativeMenuSkin { public static readonly object Primary = new object(), Button = new object(), Link = new object(); }
public class FirstOutingCard { public string Tab = "craft"; }
public static class FirstOutingGuide { public static FirstOutingCard From(object profile, string sector) => new FirstOutingCard(); }
public class NativeAccountUI { public enum Form { SignIn, Signup, Recovery, Password, Naming } public Form Current; }
