using System.Xml;
using System.Xml.Linq;

namespace CueResolve.Domain.Scripts;

/// <summary>Reads .fdx files, which are XML.</summary>
internal static class FinalDraft
{
    /// <summary>Real files stay far below this. Deep nesting would make reading very slow.</summary>
    private const int MaxDepth = 50;

    // The file comes from anyone, so nothing in it may be looked up or expanded.
    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <returns>What is wrong with the file, if anything.</returns>
    public static string? Read(string text, ScriptLines script)
    {
        XElement? content;
        try
        {
            text = text.TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
            using (var check = XmlReader.Create(new StringReader(text), Settings))
                while (check.Read())
                    if (check.Depth > MaxDepth) return "This is not a Final Draft script.";
            using var reader = XmlReader.Create(new StringReader(text), Settings);
            content = XDocument.Load(reader).Root?.Element("Content");
        }
        catch (XmlException)
        {
            return "This Final Draft file is damaged or not complete. Export it again, or paste the text instead.";
        }
        if (content is null) return "This is not a Final Draft script.";

        // Speeches side by side are nested one level deeper, notes are nested too but are not part of the script.
        foreach (var paragraph in content.Descendants("Paragraph").Where(p => !p.Ancestors("ScriptNote").Any()))
        {
            var type = paragraph.Attribute("Type")?.Value ?? "";
            foreach (var line in ScriptReader.Split(string.Concat(paragraph.Elements("Text").Select(t => t.Value))).Where(l => l.Length > 0))
                Add(type, line, script);
        }
        script.EndSpeech();
        return null;
    }

    private static void Add(string type, string line, ScriptLines script)
    {
        if (type == "Character" && SpeakerName.Split(line) is var (name, how, rest)
            && name.Length is > 0 and <= ScriptLine.SpeakerMaxLength && script.IsAllowed(name))
        {
            script.StartSpeech(name, how);
            if (rest.Length > 0) script.AddHow(rest);
            return;
        }
        if (script.IsInSpeech && type == "Parenthetical")
        {
            script.AddHow(line);
            return;
        }
        if (script.IsInSpeech && (type is "Dialogue" or "Singing" or "Lyrics"))
        {
            script.Say(line);
            return;
        }

        script.EndSpeech();
        if (ScriptHeading.TryRead(line, out var kind)) script.Add(kind, line);
        else if (type is "Scene Heading") script.Add(ScriptLineKind.Scene, line);
        else if (type is "New Act" or "Act Heading" or "Act") script.Add(ScriptLineKind.Act, line);
        else script.Add(ScriptLineKind.Direction, line);
    }
}
