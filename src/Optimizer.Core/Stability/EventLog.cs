using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Stability;

/// <summary>Reads events of a Windows log. Tests give saved events instead.</summary>
public interface IEventLog
{
    /// <summary>The events that match the XPath filter, newest first, at most <paramref name="max"/>. Throws when the log cannot be read.</summary>
    IReadOnlyList<LoggedEvent> Read(string log, string filter, int max);

    /// <summary>Time of the oldest event the log still holds; null when it is empty.</summary>
    DateTime? Oldest(string log);
}

/// <summary>
/// One event as its XML has it: the fields, never the message (that one is translated, and missing for drivers that
/// register no text). New providers name their fields, old ones only number them, and Windows Error Reporting has written
/// both, so a field is asked for by name and by place.
/// </summary>
public sealed record LoggedEvent(string Provider, int Id, DateTime Time, IReadOnlyDictionary<string, string> Named, IReadOnlyList<string> Values, byte[] Binary)
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    /// <summary>A character XML does not allow in a driver's text must not lose the whole event.</summary>
    private static readonly XmlReaderSettings Settings = new() { CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit };

    /// <summary>The field called <paramref name="name"/>, else the one at <paramref name="position"/> (from 0) of an event without names; null when absent or empty.</summary>
    public string? Text(string name, int position = -1)
    {
        var value = Named.TryGetValue(name, out var v) ? v : Named.Count == 0 && position >= 0 && position < Values.Count ? Values[position] : null;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>The field as a number, decimal or with 0x in front.</summary>
    public long? Number(string name, int position = -1) => Text(name, position) is not { } text ? null
        : text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? long.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex) ? hex : null
        : long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>
    /// A name from an event as the app shows it. Every program can write to the Application log, so the text is not trusted:
    /// no control characters (two of them are separators of fact values) and no endless names.
    /// </summary>
    public static string? Clean(string? name)
    {
        if (name is null) return null;
        var clean = new string(name.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length == 0 ? null : clean.Length <= 100 ? clean : clean[..100];
    }

    /// <summary>Null for XML that is no event or has no time.</summary>
    public static LoggedEvent? Parse(string xml)
    {
        XElement e;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), Settings);
            e = XElement.Load(reader);
        }
        catch (XmlException ex)
        {
            Log.Debug("stability", $"event not readable: {ex.Message}");
            return null;
        }
        var system = e.Element(Ns + "System");
        if (!DateTime.TryParse(system?.Element(Ns + "TimeCreated")?.Attribute("SystemTime")?.Value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var time)
            || !int.TryParse(system?.Element(Ns + "EventID")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return null;

        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var values = new List<string>();
        var binary = "";
        foreach (var d in e.Element(Ns + "EventData")?.Elements() ?? [])
        {
            if (d.Name.LocalName == "Binary") binary = d.Value;
            else if (d.Name.LocalName == "Data")
            {
                values.Add(d.Value);
                if ((string?)d.Attribute("Name") is { Length: > 0 } name) named.TryAdd(name, d.Value);
            }
        }
        // UserData holds one element of the provider's own schema with the fields below it.
        foreach (var d in e.Element(Ns + "UserData")?.Elements().FirstOrDefault()?.Elements() ?? []) named.TryAdd(d.Name.LocalName, d.Value);
        return new LoggedEvent((string?)system?.Element(Ns + "Provider")?.Attribute("Name") ?? "", id, time, named, values, Bytes(binary));
    }

    private static byte[] Bytes(string hex)
    {
        try
        {
            return Convert.FromHexString(hex.Trim());
        }
        catch (FormatException)
        {
            return [];
        }
    }
}

/// <summary>
/// The logs of this PC through the Windows Event Log API, in this process: a scan reads several logs, and one wevtutil per
/// query took longer to start than to answer. Read only.
/// </summary>
public sealed class WindowsEventLog : IEventLog
{
    /// <summary>Longest wait for the next events of a query, in ms.</summary>
    private const uint NextTimeout = 15_000;

    public IReadOnlyList<LoggedEvent> Read(string log, string filter, int max) => Query(log, filter, max, EventLogApi.QueryReverseDirection);

    public DateTime? Oldest(string log) => Query(log, "*", 1, EventLogApi.QueryForwardDirection).FirstOrDefault()?.Time;

    private static List<LoggedEvent> Query(string log, string filter, int max, uint direction)
    {
        var results = EventLogApi.EvtQuery(IntPtr.Zero, log, filter, EventLogApi.QueryChannelPath | direction);
        if (results == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastPInvokeError());
        try
        {
            var events = new List<LoggedEvent>();
            var handles = new IntPtr[64];
            while (events.Count < max)
            {
                if (!EventLogApi.EvtNext(results, (uint)Math.Min(handles.Length, max - events.Count), handles, NextTimeout, 0, out var returned))
                {
                    var error = Marshal.GetLastPInvokeError();
                    if (error == EventLogApi.ErrorNoMoreItems) break;
                    throw new Win32Exception(error);
                }
                try
                {
                    for (var i = 0; i < returned; i++)
                        if (Render(handles[i]) is { } xml && LoggedEvent.Parse(xml) is { } e) events.Add(e);
                }
                finally
                {
                    for (var i = 0; i < returned; i++) EventLogApi.EvtClose(handles[i]);
                }
                if (returned == 0) break;
            }
            return events;
        }
        finally
        {
            EventLogApi.EvtClose(results);
        }
    }

    /// <summary>The event as XML; null when it is gone (the log overwrote it meanwhile).</summary>
    private static string? Render(IntPtr handle)
    {
        EventLogApi.EvtRender(IntPtr.Zero, handle, EventLogApi.RenderEventXml, 0, null, out var size, out _);
        if (Marshal.GetLastPInvokeError() != EventLogApi.ErrorInsufficientBuffer || size == 0) return null;
        var buffer = new byte[size];
        return EventLogApi.EvtRender(IntPtr.Zero, handle, EventLogApi.RenderEventXml, size, buffer, out var used, out _)
            ? Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(used, size)).TrimEnd('\0') : null;
    }
}
