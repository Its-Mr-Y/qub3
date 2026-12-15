namespace Qub3.UnityClient
{
    // Offline reference compilation only: actual NativeApp.cs owns this property in Unity.
    public sealed class NativeApp : UnityEngine.MonoBehaviour
    {
        public Qub3.Native.Game CurrentGame => null;
        public bool MenuOpenForSocial => false;
    }
}
