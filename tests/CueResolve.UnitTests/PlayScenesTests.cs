using CueResolve.Domain.Scripts;
using static CueResolve.Domain.Scripts.ScriptLineKind;

namespace CueResolve.UnitTests;

public class PlayScenesTests
{
    private static List<PlayScene> Read(params (ScriptLineKind Kind, string Text)[] lines) =>
        PlayScenes.Read(lines.Select((line, index) => new ScriptLine
        {
            VersionId = Guid.Empty,
            Position = index,
            Kind = line.Kind,
            Text = line.Text,
            Speaker = line.Kind == Speech ? line.Text : null,
        }));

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
        var old = Read((Act, "ACT I"), (Scene, "Scene 1"), (Scene, "Dream"), (Scene, "Dream"), (Act, "ACT II"), (Scene, "Scene 1"));
        var next = Read((Act, "Act I"), (Scene, "Opening"), (Scene, "SCENE 1"), (Scene, "Dream"), (Act, "Act II"), (Scene, "Scene 1"));
        Assert.Equal(
            new Dictionary<Guid, Guid>
            {
                [old[0].HeadingId!.Value] = next[1].HeadingId!.Value,
                [old[1].HeadingId!.Value] = next[2].HeadingId!.Value,
                [old[3].HeadingId!.Value] = next[3].HeadingId!.Value,
            },
            PlayScenes.Match(old, next));
    }
}
