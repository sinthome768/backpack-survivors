using Godot;
using System.Globalization;

internal static class UiText
{
    internal const string Ore = "\uE000";
    internal const string Research = "\uE002";
    internal const string Refresh = "\uE001";

    internal static string Translate(string message) =>
        TranslationServer.Translate(message).ToString().Replace("[ore]", Ore);

    internal static string Format(string message, params object[] values) =>
        string.Format(CultureInfo.InvariantCulture, Translate(message), values);
}
