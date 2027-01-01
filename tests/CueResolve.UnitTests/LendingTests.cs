using CueResolve.Domain.Inventory;

namespace CueResolve.UnitTests;

public class LendingTests
{
    private static readonly Guid Hamlet = Guid.NewGuid(), Macbeth = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2027, 1, 5, 12, 0, 0, TimeSpan.Zero);

    private static DateOnly Day(int day) => new(2027, 1, day);
    private static Claim Reserved(Guid production, int count, int from, int to) => new(Guid.NewGuid(), production, false, count, Day(from), Day(to));
    private static Claim Lent(Guid? production, int count, int from, int? to) =>
        new(Guid.NewGuid(), production, true, count, Day(from), to is { } day ? Day(day) : null);

    [Fact]
    public void Reservations_only_clash_when_their_days_add_up_to_too_many()
    {
        Claim early = Reserved(Macbeth, 8, 1, 5), late = Reserved(Macbeth, 8, 11, 15);
        Assert.Empty(Claim.Shortage(12, Reserved(Hamlet, 4, 1, 20), [early, late]));
        Assert.Equal([early, late], Claim.Shortage(12, Reserved(Hamlet, 5, 1, 20), [late, early]));
        Assert.Empty(Claim.Shortage(12, Reserved(Hamlet, 12, 6, 10), [early, late]));
        Assert.Equal([early], Claim.Shortage(12, Reserved(Hamlet, 12, 5, 10), [early, late]));
    }

    [Fact]
    public void Three_small_ones_can_be_too_many_in_the_middle()
    {
        Claim a = Reserved(Macbeth, 5, 1, 6), b = Reserved(Guid.NewGuid(), 5, 6, 9);
        Assert.Equal([a, b], Claim.Shortage(12, Reserved(Hamlet, 3, 1, 9), [a, b]));
        Assert.Empty(Claim.Shortage(12, Reserved(Hamlet, 2, 1, 9), [a, b]));
    }

    [Fact]
    public void Taking_what_was_reserved_needs_nothing_more()
    {
        Claim own = Reserved(Hamlet, 6, 1, 9), other = Reserved(Macbeth, 6, 1, 9);
        Assert.Empty(Claim.Shortage(12, Lent(Hamlet, 6, 1, 9), [own, other]));
        Assert.Equal([other], Claim.Shortage(12, Lent(Hamlet, 7, 1, 9), [own, other]));
        Assert.Equal([own, other], Claim.Shortage(12, Lent(null, 1, 1, 9), [own, other]).OrderBy(c => c.ProductionId == Macbeth));
        // Two reservations by one production do add up.
        Assert.Equal([own], Claim.Shortage(12, Reserved(Hamlet, 7, 5, 9), [own]));
    }

    [Fact]
    public void Keeping_things_longer_than_reserved_needs_more_from_then_on()
    {
        // Already overbooked on purpose, so only the days after the reservation are new.
        Claim own = Reserved(Hamlet, 5, 1, 3), other = Reserved(Macbeth, 10, 1, 10);
        Assert.Empty(Claim.Shortage(12, Lent(Hamlet, 5, 1, 3), [own, other]));
        Assert.Equal([other], Claim.Shortage(12, Lent(Hamlet, 5, 1, 10), [own, other]));
        Assert.Empty(Claim.Shortage(12, Lent(Hamlet, 1, 1, null), [new(Guid.NewGuid(), Hamlet, false, 1, Day(1), DateOnly.MaxValue)]));
    }

    [Fact]
    public void Reservations_are_short_on_days_with_too_many()
    {
        Claim a = Reserved(Hamlet, 8, 1, 5), b = Reserved(Macbeth, 5, 5, 9), later = Reserved(Macbeth, 5, 10, 12);
        Assert.Equal(new HashSet<Guid> { a.Id, b.Id }, Claim.ShortReservations(12, [a, b, later]));
        Assert.Empty(Claim.ShortReservations(13, [a, b, later]));
        Assert.Equal(new HashSet<Guid> { a.Id }, Claim.ShortReservations(12, [a, Lent(null, 5, 1, 2)]));
        Assert.Empty(Claim.ShortReservations(8, [a, Lent(Hamlet, 8, 1, 5)]));
    }

    [Fact]
    public void A_loan_without_a_due_date_never_ends()
    {
        var lent = Lent(null, 10, 1, null);
        Assert.Equal([lent], Claim.Shortage(12, Reserved(Hamlet, 3, 30, 31), [lent]));
        var reserved = Reserved(Hamlet, 3, 30, 31);
        Assert.Equal([reserved], Claim.Shortage(12, Lent(null, 10, 1, null), [reserved]));
        Assert.Empty(Claim.Shortage(12, Lent(null, 10, 1, 29), [reserved]));
    }

    [Fact]
    public void Pieces_that_come_back_early_become_their_own_entry()
    {
        var loan = new ItemLoan { ItemId = Guid.NewGuid(), Count = 5, ProductionId = Hamlet, LentAt = Now, DueOn = Day(9), NoteOut = "In the red box" };
        var back = loan.Close(3, ItemCondition.Worn, "Scratched", Now)!;
        Assert.Equal((2, null), (loan.Count, loan.ClosedAt));
        Assert.Equal((3, (DateTimeOffset?)Now, false, ItemCondition.Worn, "Scratched"), (back.Count, back.ClosedAt, back.IsLost, back.ConditionBack, back.NoteBack));
        Assert.Equal((loan.ItemId, loan.ProductionId, loan.LentAt, loan.DueOn, loan.NoteOut), (back.ItemId, back.ProductionId, back.LentAt, back.DueOn, back.NoteOut));

        Assert.Null(loan.Close(2, null, null, Now));
        Assert.Equal((2, true, null), (loan.Count, loan.IsLost, loan.ConditionBack));
        Assert.Throws<InvalidOperationException>(() => loan.Close(1, null, null, Now));
    }
}
