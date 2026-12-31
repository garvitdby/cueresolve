using CueResolve.Domain.Scripts;

namespace CueResolve.UnitTests;

public class CueTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(0.01, true)]
    [InlineData(12.5, true)]
    [InlineData(12.505, false)]
    [InlineData(9999.99, true)]
    [InlineData(10000, false)]
    public void Numbers_have_up_to_two_decimals(double number, bool isPossible) =>
        Assert.Equal(isPossible, Cue.IsPossible((decimal)number));

    [Theory]
    [InlineData(CuePlace.Before, null, 0)]
    [InlineData(CuePlace.After, null, 2)]
    [InlineData(CuePlace.Before, "THERE", 1)]
    [InlineData(CuePlace.After, "gone", 2)]
    [InlineData(CuePlace.Before, "gone", 0)]
    public void A_cue_stays_with_its_word_when_the_line_is_split(CuePlace place, string? word, int part)
    {
        var cue = new Cue { VersionId = Guid.Empty, LineId = Guid.Empty, Type = CueType.Light, Number = 1, Place = place, Word = word };
        Assert.Equal(part, cue.PartAfterSplit(["Who's", "there?", "Speak!"]));
    }

    [Theory]
    [InlineData("art", 1)]
    [InlineData("hear", 0)]
    [InlineData("राम", 3)]
    public void A_whole_word_counts_before_a_part_of_one(string word, int part)
    {
        var cue = new Cue { VersionId = Guid.Empty, LineId = Guid.Empty, Type = CueType.Light, Number = 1, Place = CuePlace.After, Word = word };
        Assert.Equal(part, cue.PartAfterSplit(["My heart breaks.", "The art is long.", "रामू आया", "कहाँ है राम?"]));
    }
}
