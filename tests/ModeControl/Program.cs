using AorusLcdManager;

byte[] f12 = [0xD6, 0x12, 0x01, 0x02];
byte[] original = [0xDE, 0x0B, 1, 0];
byte[] builtIn = [0xDE, 0x02, 1, 0];

var panel = new FakePanel(f12, original, builtIn);
Require(new ModeControl(panel).Apply(Screen.BuiltIn2) == Screen.BuiltIn2, "change verified");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x02, 0xDE }), "select and verify sequence");
panel = new FakePanel(f12, builtIn, original);
Require(new ModeControl(panel).Apply(Screen.OriginalLoop) == Screen.OriginalLoop, "restore verified");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x0B, 0xDE }), "restore sequence");
panel = new FakePanel(f12, original);
new ModeControl(panel).Apply(Screen.OriginalLoop);
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE }), "already selected mode is untouched");
panel = new FakePanel(f12, original);
Require(new ModeControl(panel).Read() == Screen.OriginalLoop, "read recognizes original loop");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE }), "read only queries");
RejectBeforeSelection(new FakePanel([0xD6, 0x14, 1, 2], original), "firmware mismatch");
RejectBeforeSelection(new FakePanel(f12, [0xDE, 0x03, 1, 0]), "unverified starting mode");
RejectBeforeSelection(new FakePanel(f12, [0xDE, 0x0B, 2, 0]), "panel off");
RejectBeforeSelection(new FakePanel(f12, [0xD6, 0x0B, 1, 0]), "stale reply opcode");
RejectBeforeSelection(new FakePanel(f12, [0xDE, 0x0B, 1]), "short reply");

byte[] animation = [0xDE, 0x06, 1, 1];
panel = new FakePanel(f12, animation);
Require(new ModeControl(panel).Read() == Screen.UploadedAnimation, "read recognizes uploaded animation");
panel = new FakePanel(f12, animation, original);
Require(new ModeControl(panel).Apply(Screen.OriginalLoop) == Screen.OriginalLoop, "leave uploaded animation");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x0B, 0xDE }), "leave animation sequence");
panel = new FakePanel(f12, builtIn, animation);
Require(new ModeControl(panel).Apply(Screen.UploadedAnimation) == Screen.UploadedAnimation, "show uploaded animation");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x06, 0xDE }), "show animation sequence");
RejectBeforeSelection(new FakePanel(f12, [0xDE, 0x04, 1, 0]), "static image mode is not a verified start");

panel = new FakePanel(f12, original, original);
MustFail(() => new ModeControl(panel).Apply(Screen.BuiltIn2), "verification mismatch");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x02, 0xDE }), "no automatic retry");

panel = new FakePanel(f12, original) { FailSelection = true };
MustFail(() => new ModeControl(panel).Apply(Screen.BuiltIn2), "selection failure");
Require(panel.Transfers.SequenceEqual(new[] { 0xD6, 0xDE, 0x02 }), "no transfer after failed write");
Console.WriteLine("All 15 offline mode-control scenarios passed.");

static void RejectBeforeSelection(FakePanel panel, string context)
{
    MustFail(() => new ModeControl(panel).Apply(Screen.BuiltIn2), context);
    Require(panel.Transfers.All(code => code is 0xD6 or 0xDE), context + " sent a mode selection");
}

static void MustFail(Action operation, string context)
{
    try { operation(); }
    catch (InvalidOperationException) { return; }
    throw new Exception(context + " unexpectedly succeeded");
}

static void Require(bool success, string context)
{
    if (!success) throw new Exception(context);
}

sealed class FakePanel(params byte[][] replies) : IPanelTransport
{
    private readonly Queue<byte[]> pending = new(replies);
    public List<int> Transfers { get; } = [];
    public bool FailSelection { get; init; }
    public byte[] ReadFirmware() => Reply(0xD6);
    public byte[] ReadMode() => Reply(0xDE);
    public void Select(Screen screen)
    {
        Transfers.Add((byte)screen);
        if (FailSelection) throw new InvalidOperationException("Simulated write error.");
    }

    private byte[] Reply(byte code)
    {
        Transfers.Add(code);
        return pending.Dequeue();
    }
}
