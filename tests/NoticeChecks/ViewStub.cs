// Test-only IMGUI boundary: real ProposedSourceNoticeView is separately compiled with
// genuine Unity references. No replacement of Game, bridge, notices or other Core.
namespace Qub3.UnityClient
{
    public sealed class ProposedSourceNoticeView
    {
        public ProposedSourceNoticeView(Qub3.Native.NoticeAssist.ScopedSourceNotices state) { }
        public void DrawKnown(bool on, float width, float height) { }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public bool DiagnosticCenterLabelSubmitted { get; set; }
#endif
    }
}
