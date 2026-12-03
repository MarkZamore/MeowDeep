using System;
using Fusion;

namespace MeowDeep.Cloud
{
    internal static class FusionSettings
    {
        public static StartGameArgs ForRegion(string region)
        {
            var settings = global::Fusion.Photon.Realtime.PhotonAppSettings.Global.AppSettings.GetCopy();
            if (!Guid.TryParse(settings.AppIdFusion, out _) || !Guid.TryParse(settings.AppIdVoice, out _))
                throw new InvalidOperationException("Укажите App ID Fusion 2 и Voice в PhotonAppSettings.");
            settings.AppVersion = RadioLink.Protocol;
            settings.FixedRegion = region?.Trim().ToLowerInvariant() ?? "";
            return new StartGameArgs { CustomPhotonAppSettings = settings };
        }
    }
}
