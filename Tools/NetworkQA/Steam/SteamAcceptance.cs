using System;
using System.Collections;
using System.IO;
using MeowDeep.Cloud;
using Photon.Realtime;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MeowDeep.Acceptance
{
    public sealed class SteamAcceptance : MonoBehaviour
    {
        string log;
        bool failed, overlayActive;
        Callback<GameOverlayActivated_t> overlay;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            var root=new GameObject("Steam acceptance");
            DontDestroyOnLoad(root);
            root.AddComponent<SteamAcceptance>();
        }
        void Check(bool condition,string message)
        {
            File.AppendAllText(log,(condition ? "PASS " : "FAIL ")+message+Environment.NewLine);
            if (!condition) failed=true;
        }
        IEnumerator Until(Func<bool> condition,float seconds)
        {
            double end=Time.realtimeSinceStartupAsDouble+seconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble<end) yield return null;
        }
        bool MenuReady()=>Expedition.I && SceneManager.GetActiveScene().name=="Menu";
        IEnumerator Start()
        {
            log=Path.Combine(Path.GetDirectoryName(Application.dataPath),"steam-acceptance.log");
            File.WriteAllText(log,"PID "+System.Diagnostics.Process.GetCurrentProcess().Id+Environment.NewLine);
            yield return Until(MenuReady,25);
            Check(MenuReady() && !RadioLink.IsConnected,"Menu opens offline");
            RadioLink.BrowseSteam(true);
            bool firstBrowse=RadioLink.Status.Length==0;
            if (firstBrowse) firstBrowse=SteamUser.BLoggedOn();
            Check(firstBrowse,"First Steam browse logged on. "+RadioLink.Status);
            RadioLink.Cancel();
            RadioLink.BrowseSteam(true);
            Check(RadioLink.Status.Length==0,"Second Steam browse. "+RadioLink.Status);
            if (!firstBrowse) { Application.Quit(2); yield break; }
            overlay=Callback<GameOverlayActivated_t>.Create(change=>{ if (change.m_bActive!=0) overlayActive=true; });
            RadioLink.HostSteam();
            yield return Until(()=>RadioLink.IsConnected || !RadioLink.Busy,40);
            Check(RadioLink.IsConnected && RadioLink.IsSteam,"Steam host + Photon Realtime. "+RadioLink.Status);
            if (!RadioLink.IsConnected) { Application.Quit(2); yield break; }
            string id=RadioLink.SteamId;
            var lobby=new CSteamID(ulong.Parse(id));
            yield return Until(()=>SteamMatchmaking.GetLobbyData(lobby,"phase")=="Lobby",6);
            Check(SteamMatchmaking.GetLobbyOwner(lobby)==SteamUser.GetSteamID() && SteamMatchmaking.GetLobbyMemberLimit(lobby)==6,
                "Steam lobby "+id+" owner and 6 seats");
            string room=SteamMatchmaking.GetLobbyData(lobby,"room");
            string region=SteamMatchmaking.GetLobbyData(lobby,"region");
            Check(Expedition.I.State.phase=="Lobby" && SteamMatchmaking.GetLobbyData(lobby,"phase")=="Lobby" &&
                !string.IsNullOrEmpty(room) && !string.IsNullOrEmpty(region),"Published room "+room+" region "+region);
            var voice=FindFirstObjectByType<CrewVoice>();
            yield return Until(()=>voice && voice.Client.State==ClientState.Joined,30);
            Check(voice && voice.Client.State==ClientState.Joined,"Photon Voice room "+(voice ? voice.Client.CurrentRoom?.Name : "missing"));
            yield return Until(()=>SteamUtils.IsOverlayEnabled(),8);
            File.AppendAllText(log,"Overlay advertised "+SteamUtils.IsOverlayEnabled()+Environment.NewLine);
            RadioLink.Invite();
            yield return Until(()=>overlayActive,10);
            File.AppendAllText(log,(overlayActive ? "PASS " : "UNVERIFIED ")+"Steam invite overlay callback"+Environment.NewLine);
            Expedition.I.Leave();
            yield return Until(MenuReady,12);
            RadioLink.JoinSteam(id);
            yield return Until(()=>!RadioLink.Busy,23);
            Check(!RadioLink.IsConnected && !RadioLink.Busy && RadioLink.Status.Contains("закрыто"),"Closed lobby refused. "+RadioLink.Status);
            Expedition.I.Solo();
            yield return Until(()=>Expedition.I.IsSolo && SceneManager.GetActiveScene().name=="Lobby",15);
            Check(Expedition.I.IsSolo && !RadioLink.IsConnected && !RadioLink.SendingVoice,"Solo after Steam session");
            overlay.Dispose();
            File.AppendAllText(log,(failed ? "FAIL" : overlayActive ? "PASS" : "PARTIAL")+Environment.NewLine);
            Application.Quit(failed ? 2 : overlayActive ? 0 : 3);
        }
    }
}
