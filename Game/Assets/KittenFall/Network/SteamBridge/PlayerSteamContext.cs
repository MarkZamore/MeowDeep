namespace Steamworks
{
    public static class PlayerSteamContext
    {
        public static bool Attach()
        {
            if (!CSteamAPIContext.Init()) return false;
            CallbackDispatcher.Initialize();
            return true;
        }
    }
}
