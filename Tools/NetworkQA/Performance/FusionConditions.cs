using System;
using System.IO;
using Fusion;
using UnityEngine;

namespace MeowDeep.Cloud
{
    public static class PerformanceConditions
    {
        public static void ConfigureRoute(ref StartGameArgs args)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-meowFusionRelay") >= 0)
                args.DisableNATPunchthrough = true;
        }

        public static void RecordRoute(NetworkRunner runner)
        {
            if (runner.IsServer) return;
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-meowPerf");
            if (index < 0 || index + 1 >= args.Length) return;
            File.WriteAllText(Path.Combine(args[index + 1], "connection.txt"), runner.CurrentConnectionType.ToString());
        }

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
