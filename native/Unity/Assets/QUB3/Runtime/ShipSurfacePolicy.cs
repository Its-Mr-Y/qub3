namespace Qub3.UnityClient
{
    // _partB.js body/glow material gate. Remote eligibility is checked by Core's
    // sampled P/Q/V and typed flags before the caller supplies visible=true.
    public static class ShipSurfacePolicy
    {
        public static bool CloakBody(bool visible, bool isLocal, double ownCloakSeconds, int? remoteFlags) =>
            visible && (isLocal ? ownCloakSeconds > 0 :
                remoteFlags.HasValue && (remoteFlags.Value & 128) != 0);
    }
}
