using CueResolve.Domain.Scripts;
using static CueResolve.Domain.Scripts.ScriptLineKind;

namespace CueResolve.UnitTests;

public class PlayScenesTests
{
    private static List<PlayScene> Read(params (ScriptLineKind Kind, string Text)[] lines) => PlayScenes.Read(Lines(lines));

    private static List<ScriptLine> Lines(params (ScriptLineKind Kind, string Text)[] lines) =>
        lines.Select((line, index) => new ScriptLine
        {
            VersionId = Guid.Empty,
            Position = index,
            Kind = line.Kind,
            Text = line.Text,
            Speaker = line.Kind == Speech ? line.Text : null,
        }).ToList();

    [Fact]
    public void Scenes_know_their_act_and_who_speaks_in_them()
    {
        var scenes = Read((Act, "ACT I"), (Direction, "A hall."), (Scene, "Scene 1"), (Speech, "RAM"), (Speech, "Sita"), (Speech, "Ram"),
            (Scene, "Scene 2"), (Act, "ACT II"), (Scene, "Scene 1"), (Speech, "Sita"));
        Assert.Equal([("ACT I", "Scene 1", "RAM,Sita"), ("ACT I", "Scene 2", ""), ("ACT II", "Scene 1", "Sita")],
            scenes.Select(s => (s.Act!, s.Title!, string.Join(',', s.Speakers))));
        Assert.All(scenes, s => Assert.NotNull(s.HeadingId));
    }

    [Fact]
    public void Speeches_outside_a_scene_are_not_lost()
    {
        var scenes = Read((Speech, "Narrator"), (Act, "ACT I"), (Speech, "Ram"), (Scene, "Scene 1"), (Act, "ACT II"), (Speech, "Sita"));
        Assert.Equal([(null, null), (null, "ACT I"), ("ACT I", "Scene 1"), (null, "ACT II")], scenes.Select(s => (s.Act, s.Title)));
        Assert.Null(scenes[0].HeadingId);
        Assert.Empty(Read());
        Assert.Empty(Read((Direction, "Nothing happens.")));
    }

    [Fact]
    public void A_scene_is_found_again_in_a_new_version()
    {
        var oldLines = Lines((Act, "ACT I"), (Scene, "Scene 1"), (Scene, "Dream"), (Speech, "Ram"), (Scene, "Dream"), (Speech, "Sita"),
            (Act, "ACT II"), (Scene, "Scene 1"));
        var nextLines = Lines((Act, "Act I"), (Scene, "Opening"), (Scene, "SCENE 1"), (Scene, "Dream"), (Speech, "Ram"), (Act, "Act II"), (Scene, "Scene 1"));
        var (old, next) = (PlayScenes.Read(oldLines), PlayScenes.Read(nextLines));
        Assert.Equal(
            new Dictionary<Guid, Guid>
            {
                [old[0].HeadingId!.Value] = next[1].HeadingId!.Value,
                [old[1].HeadingId!.Value] = next[2].HeadingId!.Value,
                [old[3].HeadingId!.Value] = next[3].HeadingId!.Value,
            },
            PlayScenes.Match(old, next, new(oldLines, nextLines)));
    }

    [Fact]
    public void A_scene_with_a_corrected_heading_is_found_again()
    {
        var oldLines = Lines((Scene, "Scene 1"), (Speech, "Ram"), (Scene, "Scene 2"), (Speech, "Sita"));
        var nextLines = Lines((Scene, "Scene 1, a garden"), (Speech, "Ram"), (Scene, "Scene 2"), (Speech, "Sita"));
        var (old, next) = (PlayScenes.Read(oldLines), PlayScenes.Read(nextLines));
        var matches = PlayScenes.Match(old, next, new(oldLines, nextLines));
        Assert.Equal(next.Select(s => s.HeadingId!.Value), old.Select(s => matches[s.HeadingId!.Value]));
    }

    [Fact]
    public void A_scene_that_moved_is_found_by_its_heading()
    {
        var oldLines = Lines((Scene, "Garden"), (Speech, "Ram"), (Speech, "Sita"), (Scene, "Palace"), (Speech, "Ravi"));
        var nextLines = Lines((Scene, "Palace"), (Speech, "Ravi"), (Scene, "Garden"), (Speech, "Ram"), (Speech, "Sita"));
        var (old, next) = (PlayScenes.Read(oldLines), PlayScenes.Read(nextLines));
        var matches = PlayScenes.Match(old, next, new(oldLines, nextLines));
        Assert.Equal([next[1].HeadingId!.Value, next[0].HeadingId!.Value], old.Select(s => matches[s.HeadingId!.Value]));
    }
}
