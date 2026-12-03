using System;
using Fusion;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public static class PerformanceConditions
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Configure()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-meowFusionDelay");
            if (i < 0 || i + 1 >= args.Length || !int.TryParse(args[i + 1], out int ms)) return;
            var config = NetworkProjectConfig.Global.NetworkConditions;
            config.Enabled = true;
            config.DelayMin = config.DelayMax = ms / 1000f;
            config.AdditionalJitter = .018f;
            config.LossChanceMin = config.LossChanceMax = .015f;
            config.AdditionalLoss = 0;
            Debug.Log("Performance probe enabled Fusion delay " + ms + " ms, jitter 0-18 ms and loss 1.5%");
        }
    }
}
