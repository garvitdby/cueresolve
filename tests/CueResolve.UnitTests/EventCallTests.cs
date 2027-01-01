using CueResolve.Domain.Scheduling;
using static CueResolve.Domain.Scheduling.CallReply;

namespace CueResolve.UnitTests;

public class EventCallTests
{
    [Theory]
    [InlineData(60, Confirmed, null, Declined, false, null, Declined)] // The other time is earlier, so its answer counts.
    [InlineData(60, Confirmed, null, null, false, null, null)]
    [InlineData(null, Confirmed, 60, Declined, false, null, Confirmed)]
    [InlineData(null, null, 60, Declined, false, null, null)]
    [InlineData(30, null, 30, Declined, false, 30, Declined)]
    [InlineData(30, Confirmed, 30, Declined, false, 30, Confirmed)]
    [InlineData(60, Confirmed, null, null, true, null, Confirmed)] // Over, so the answer is a record.
    [InlineData(null, null, 60, Declined, true, null, Declined)]
    public void Two_calls_become_one(
        int? offset, CallReply? reply, int? otherOffset, CallReply? otherReply, bool isOver, int? expectedOffset, CallReply? expected)
    {
        static EventCall Call(int? offset, CallReply? reply)
        {
            var call = new EventCall { EventId = Guid.Empty, ContactId = Guid.Empty, CallOffset = offset };
            call.Answer(reply, DateTimeOffset.UnixEpoch);
            return call;
        }
        var kept = Call(offset, reply);
        kept.Absorb(Call(otherOffset, otherReply), isOver);
        Assert.Equal((expectedOffset, expected, expected is null), (kept.CallOffset, kept.Reply, kept.RepliedAt is null));
    }
}
