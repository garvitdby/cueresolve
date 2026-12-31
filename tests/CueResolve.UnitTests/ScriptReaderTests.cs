using System.Text;
using CueResolve.Domain.Scripts;
using static CueResolve.Domain.Scripts.ScriptLineKind;

namespace CueResolve.UnitTests;

public class ScriptReaderTests
{
    private static ReadScript Read(string text, string file = "play.txt", params string[] notNames) => ScriptReader.Read(file, text, notNames);

    private static void Same(ReadScript script, params ReadLine[] expected)
    {
        Assert.Null(script.Error);
        Assert.Equal(expected, script.Lines);
    }

    [Theory]
    [InlineData("ACT ONE", Act)]
    [InlineData("Act 2: The storm", Act)]
    [InlineData("ACT III", Act)]
    [InlineData("First Act", Act)]
    [InlineData("पहला अंक", Act)]
    [InlineData("अंक १", Act)]
    [InlineData("अंक - दो", Act)]
    [InlineData("SCENE IV. A room in the castle", Scene)]
    [InlineData("Scene 2a - Later", Scene)]
    [InlineData("ACT I, SCENE 2", Scene)]
    [InlineData("अंक 1, दृश्य 2", Scene)]
    [InlineData("दृश्य १२", Scene)]
    [InlineData("दृश्य : जंगल", Scene)]
    [InlineData("(दूसरा दृश्य)", Scene)]
    [InlineData("तृतीय दृश्य – राजसभा", Scene)]
    [InlineData("Prologue", Scene)]
    [InlineData("प्रस्तावना", Scene)]
    public void Headings_are_found_in_both_languages(string line, ScriptLineKind kind) => Same(Read(line), new ReadLine(kind, line));

    [Theory]
    [InlineData("Act quickly, before he comes.")]
    [InlineData("Scene in the garden")]
    [InlineData("The first act was long")]
    [InlineData("अंकुर एक पौधा है")]
    [InlineData("एक दृश्यमान छाया")]
    public void Other_sentences_are_not_headings(string line) => Same(Read(line), new ReadLine(Direction, line));

    [Fact]
    public void Hindi_with_names_before_the_speech()
    {
        Same(Read("""
            पहला दृश्य

            स्थान : बाज़ार
            (महंत जी दो चेलों के साथ आते हैं)

            महंत : बच्चा नारायण दास! यह नगर तो दूर से बड़ा सुंदर दिखलाई पड़ता है।
            देख, कुछ भिक्षा मिले।
            नारायण दास (हाथ जोड़कर): गुरु जी महाराज!
            महन्त ः अच्छा।
            (जाता है)
            महंत: बहुत लोभ मत करना।
            """),
            new(Scene, "पहला दृश्य"),
            new(Direction, "स्थान : बाज़ार".Normalize()),
            new(Direction, "(महंत जी दो चेलों के साथ आते हैं)"),
            new(Speech, "बच्चा नारायण दास! यह नगर तो दूर से बड़ा सुंदर दिखलाई पड़ता है।".Normalize(), "महंत"),
            new(Speech, "देख, कुछ भिक्षा मिले।", "महंत"),
            new(Speech, "(हाथ जोड़कर) गुरु जी महाराज!".Normalize(), "नारायण दास"),
            new(Speech, "अच्छा।", "महन्त"),
            new(Direction, "(जाता है)"),
            new(Speech, "बहुत लोभ मत करना।", "महंत"));
    }

    [Fact]
    public void English_with_names_above_the_speech()
    {
        Same(Read("""
            ACT I
            SCENE I. Elsinore. A platform before the castle.

            FRANCISCO at his post. Enter to him BERNARDO

            BERNARDO
            Who's there?

            FRANCISCO (sharply)
            Nay, answer me:
            stand, and unfold yourself.
            Exit

            BERNARDO
            Long live the king!
            """),
            new(Act, "ACT I"),
            new(Scene, "SCENE I. Elsinore. A platform before the castle."),
            new(Direction, "FRANCISCO at his post. Enter to him BERNARDO"),
            new(Speech, "Who's there?", "BERNARDO"),
            new(Speech, "(sharply) Nay, answer me:", "FRANCISCO"),
            new(Speech, "stand, and unfold yourself.", "FRANCISCO"),
            new(Direction, "Exit"),
            new(Speech, "Long live the king!", "BERNARDO"));
    }

    [Fact]
    public void Hindi_names_above_the_speech_are_told_by_repetition()
    {
        var script = Read("राम\nकहाँ थे?\n\nश्याम\nघर पर।\n\nराम\nअच्छा।\n\nश्याम\nचलो।\n\nरात\nहो गई");
        Assert.Equal(["राम", "श्याम", "राम", "श्याम", null, null], script.Lines.Select(l => l.Speaker));
    }

    [Theory]
    [InlineData("राम - कहाँ थे?\nश्याम – घर पर।\nराम- अच्छा।\nश्याम — चलो।")]
    [InlineData("HAMLET. Where?\nGHOST. Here.\nHAMLET. Oh.\nGHOST. Swear.")]
    [InlineData("Ram: Where?\n\nShyam: Home.\n\nRam: Well.\n\nShyam: Come.")]
    [InlineData("RAM\n\nWhere?\n\nSHYAM\n\nHome.\n\nRAM\n\nWell.\n\nSHYAM\n\nCome.")]
    public void Other_ways_to_write_names(string text)
    {
        var script = Read(text);
        Assert.Equal(4, script.Lines.Count);
        Assert.All(script.Lines, l => Assert.Equal(Speech, l.Kind));
        Assert.Equal(2, script.Lines.Select(l => l.Speaker).Distinct().Count());
    }

    [Fact]
    public void What_is_not_a_name_goes_back_into_the_speech()
    {
        const string text = "Ram: Listen.\nI say: go home.\nRam: Now.";
        Assert.Equal(["Ram", "I say", "Ram"], Read(text).Lines.Select(l => l.Speaker));
        Same(Read(text, notNames: "I say"),
            new(Speech, "Listen.", "Ram"), new(Speech, "I say: go home.", "Ram"), new(Speech, "Now.", "Ram"));
    }

    [Fact]
    public void Times_links_and_labels_are_not_speakers() =>
        Assert.All(Read("10:30 in the morning\n\nhttps://example.com\n\nTime: night\n\nसमय : रात").Lines, l => Assert.Null(l.Speaker));

    [Fact]
    public void One_person_written_two_ways_is_one_speaker()
    {
        // The same letters stored composed and decomposed, and different capitals.
        var script = Read("हाज़िर: एक।\nहाज़िर: दो।\nRAM: One.\nRam: Two.".Replace("RAM", "Ram").Replace("Ram: One", "RAM: One"));
        Assert.Equal(["हाज़िर".Normalize(), "RAM"], script.Lines.Select(l => l.Speaker).Distinct());
        Assert.All(script.Lines, l => Assert.True(l.Text.IsNormalized(NormalizationForm.FormC)));
    }

    [Fact]
    public void Brackets_can_run_over_lines_and_a_name_without_a_speech_is_kept()
    {
        Same(Read("Ram: Go.\n(He leaves\nslowly.)\nRam: Gone.\n\nSita:"),
            new(Speech, "Go.", "Ram"), new(Direction, "(He leaves"), new(Direction, "slowly.)"), new(Speech, "Gone.", "Ram"), new(Direction, "Sita"));
    }

    [Fact]
    public void Fountain_files()
    {
        Same(Read("""
            Title: Hamlet
            Author: Shakespeare

            # Act One

            ## Scene 1

            = What happens here

            INT. CASTLE - NIGHT

            The guards wait. [[ask about
            the lamps]]

            BERNARDO
            (whispering)
            Who's **there**?
            ~A song

            @राम ^
            कौन?

            BERNARDO (CONT'D)
            Me. /* cut
            this */

            > CUT TO:
            """, "hamlet.fountain"),
            new(Act, "Act One"), new(Scene, "Scene 1"), new(Scene, "INT. CASTLE - NIGHT"), new(Direction, "The guards wait."),
            new(Speech, "(whispering) Who's there?", "BERNARDO"), new(Speech, "A song", "BERNARDO"),
            new(Speech, "कौन?", "राम"), new(Speech, "Me.", "BERNARDO"), new(Direction, "CUT TO:"));
    }

    private static string Fdx(string content) => $"""
        <?xml version="1.0" encoding="UTF-8" standalone="no" ?>
        <FinalDraft DocumentType="Script" Template="No" Version="5"><Content>{content}</Content>
        <TitlePage><Content><Paragraph><Text>By someone</Text></Paragraph></Content></TitlePage></FinalDraft>
        """;

    [Fact]
    public void Final_Draft_files()
    {
        Same(Read(Fdx("""
            <Paragraph Type="Scene Heading"><Text>INT. HALL</Text></Paragraph>
            <Paragraph Type="Action"><ScriptNote><Paragraph><Text>a private note</Text></Paragraph></ScriptNote><Text>They </Text><Text Style="Bold">wait.</Text></Paragraph>
            <Paragraph Type="Character"><Text>राम (O.S.)</Text></Paragraph>
            <Paragraph Type="Parenthetical"><Text>(softly)</Text></Paragraph>
            <Paragraph Type="Dialogue"><Text>कौन है?</Text></Paragraph>
            <Paragraph><DualDialogue><Paragraph Type="Character"><Text>SITA</Text></Paragraph><Paragraph Type="Dialogue"><Text>Me.</Text></Paragraph></DualDialogue></Paragraph>
            <Paragraph Type="Action"><Text>ACT TWO</Text></Paragraph>
            """), "play.fdx"),
            new(Scene, "INT. HALL"), new(Direction, "They wait."), new(Speech, "(O.S.) (softly) कौन है?", "राम"),
            new(Speech, "Me.", "SITA"), new(Act, "ACT TWO"));
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a SYSTEM \"file:///etc/passwd\">]><FinalDraft><Content><Paragraph><Text>&a;</Text></Paragraph></Content></FinalDraft>")]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY a \"ha\"><!ENTITY b \"&a;&a;&a;\">]><FinalDraft><Content><Paragraph><Text>&b;</Text></Paragraph></Content></FinalDraft>")]
    [InlineData("<?xml version=\"1.0\"?><FinalDraft><Content>")]
    [InlineData("<?xml version=\"1.0\"?><html/>")]
    public void Harmful_or_broken_Final_Draft_files_are_refused(string xml)
    {
        var script = Read(xml, "play.fdx");
        Assert.NotNull(script.Error);
        Assert.Empty(script.Lines);
    }

    [Fact]
    public void Limits()
    {
        Assert.NotNull(Read(" \n\n ").Error);
        Assert.Null(Read(string.Concat(Enumerable.Repeat("a\n", ScriptReader.MaxLines))).Error);
        Assert.NotNull(Read(string.Concat(Enumerable.Repeat("a\n", ScriptReader.MaxLines + 1))).Error);
        var words = string.Join(' ', Enumerable.Repeat("शब्द", 1500));
        var parts = Read(words).Lines;
        Assert.All(parts, l => Assert.InRange(l.Text.Length, 1, ScriptLine.TextMaxLength));
        Assert.Equal(words, string.Join(' ', parts.Select(l => l.Text)));
    }

    [Fact]
    public void Old_Hindi_fonts_are_noticed()
    {
        Assert.True(Read("jke gS vkSj ';ke ugha gS\nog ?kj esa gS dk ds").HasOldHindiFont);
        Assert.False(Read("राम है और श्याम नहीं है\nवह घर में है").HasOldHindiFont);
        Assert.False(Read("Ram is here and Shyam is not. He is at home.").HasOldHindiFont);
    }
}
