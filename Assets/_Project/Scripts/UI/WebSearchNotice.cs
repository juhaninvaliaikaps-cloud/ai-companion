namespace AICompanion.UI
{
    /// <summary>
    /// JUH-277 (Jussi, 2026-12-05): /search also works in private mode, so a private model can use
    /// current results, but the search words go to Google News. In private mode (or with the 18+
    /// gate open) the line says so, so the user knows what leaves the PC; the chat stays local.
    /// </summary>
    public static class WebSearchNotice
    {
        public const string Public = "Searching the web...";

        public const string Private = "Searching the web. Your search words go to Google News; the chat itself stays on this PC.";

        public static string Line(bool keepsLocal)
        {
            return keepsLocal ? Private : Public;
        }
    }
}
