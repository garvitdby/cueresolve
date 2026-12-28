using CueResolve.Domain.Contacts;

namespace CueResolve.UnitTests;

public class ContactTests
{
    [Theory]
    [InlineData("98765 43210", "+919876543210")]
    [InlineData("098765-43210", "+919876543210")]
    [InlineData("+91 98765 43210", "+919876543210")]
    [InlineData("0091 9876543210", "+919876543210")]
    [InlineData("919876543210", "+919876543210")]
    [InlineData("'9876543210", "+919876543210")]
    [InlineData("9876543210.0", "+919876543210")]
    [InlineData("98765.43210", "+919876543210")]
    [InlineData("९८७६५४३२१०", "+919876543210")]
    [InlineData("011-2345 6789", "01123456789")]
    [InlineData("+44 (20) 7946 0958", "+442079460958")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void Phones_get_one_format(string? input, string? expected)
    {
        Assert.True(ContactDetails.TryCleanPhone(input, out var phone));
        Assert.Equal(expected, phone);
    }

    [Theory]
    [InlineData("9.19877E+11")]
    [InlineData("12345")]
    [InlineData("98765 43210 / 98765 43211")]
    [InlineData("ask Ravi")]
    [InlineData("+")]
    public void Bad_phones_are_refused(string input) => Assert.False(ContactDetails.TryCleanPhone(input, out _));

    [Theory]
    [InlineData(" Asha@Example.COM ", "asha@example.com")]
    [InlineData("", null)]
    public void Emails_are_lower_case(string input, string? expected)
    {
        Assert.True(ContactDetails.TryCleanEmail(input, out var email));
        Assert.Equal(expected, email);
    }

    [Theory]
    [InlineData("asha")]
    [InlineData("asha@home")]
    [InlineData("a@b.com, c@d.com")]
    public void Bad_emails_are_refused(string input) => Assert.False(ContactDetails.TryCleanEmail(input, out _));

    [Fact]
    public void Names_and_tags_are_tidied()
    {
        Assert.Equal("Asha Rao", ContactDetails.CleanName("  Asha \n  Rao\0 "));
        Assert.Equal(["actor", "lights"], ContactDetails.CleanTags([" Actor", "actor ", "", "Lights"]));
    }

    [Theory]
    [InlineData("Someone", "+911", null, "phone")]
    [InlineData("Someone", null, "a@x.in", "email")]
    [InlineData("asha rao", null, null, "name")]
    [InlineData("Asha Rao", "+912", null, null)] // same name, different phone: another person
    [InlineData("Someone", null, null, null)]
    public void Known_people_are_recognized(string name, string? phone, string? email, string? expected)
    {
        var matcher = new ContactMatcher();
        matcher.Add("Asha Rao", "+911", "a@x.in");
        Assert.Equal(expected, matcher.Match(name, phone, email));
    }

    [Fact]
    public void Merging_keeps_own_details_and_fills_the_blanks()
    {
        var login = Guid.NewGuid();
        var kept = new Contact { Name = "Asha", Phone = "+911", Tags = ["actor"], Note = "Knee injury" };
        kept.Absorb(new Contact { Name = "asha.r", Phone = "+912", Email = "a@x.in", UserId = login, Tags = ["lights", "actor"], Note = "Has a van" });

        Assert.Equal(("Asha", "+911", "a@x.in", login), (kept.Name, kept.Phone, kept.Email, kept.UserId!.Value));
        Assert.Equal(["actor", "lights"], kept.Tags);
        Assert.Equal("Knee injury\nHas a van", kept.Note);
    }

    [Fact]
    public void Two_logins_cannot_be_merged()
    {
        var kept = new Contact { Name = "A", UserId = Guid.NewGuid() };
        Assert.Throws<InvalidOperationException>(() => kept.Absorb(new Contact { Name = "B", UserId = Guid.NewGuid() }));
    }
}
