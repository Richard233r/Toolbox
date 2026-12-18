namespace Toolbox
{
    internal static class AppVersion
    {
        internal const string Number = "1.11.0";
        internal const string Assembly = "1.11.0.0";
        internal static string Label(bool english) { return (english ? "Toolbox v" : "实用工具箱 v") + Number; }
        internal static string Label(string language) { return Label(language == "en-US"); }
    }
}