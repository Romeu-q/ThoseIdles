namespace ThoseIdles
{
    /// Pastas do app no Android (o código compartilhado com o PC pergunta por elas).
    public static class AppPaths
    {
        public static string Root { get; set; } = "";
    }
}

namespace ThoseIdles.Services
{
    public static class ProfileManager
    {
        public static string ProfileNameForSlot(int slot) => $"conta{slot}";
    }
}

namespace ThoseIdles.Services
{
    /// No celular não há aviso de atualização do jogo nem lives da Twitch/Kick.
    public static class GameUpdateWatcher
    {
        public static void ConferirWelcome(System.Text.Json.JsonElement root) { }
    }

    public static class BrowserSession
    {
        public const int MaxLivesPerAccount = 0;
        public static bool IsValidLiveId(string? id) => false;
    }
}
