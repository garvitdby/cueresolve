using System.Net;
using CueResolve.Api.Contacts;

namespace CueResolve.IntegrationTests;

public class ContactImportTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("Name,Mobile No.,E-mail,Department\nरवि कुमार,98765 43210,Ravi@x.in,\"Lights, Sound\"")]
    [InlineData("\uFEFFfull name;WhatsApp;Email ID;Tags\r\nरवि कुमार;+91-98765-43210;ravi@x.in;lights/sound\r\n;;;\r\n")]
    [InlineData("नाम\tमोबाइल\tईमेल\tRole\nरवि कुमार\t९८७६५४३२१०\travi@x.in\tLights | Sound")]
    [InlineData("First Name,Last Name,Phone 1 - Value,E-mail 1 - Value,Group\nरवि,कुमार,09876543210,ravi@x.in,lights;sound")]
    public async Task Common_spreadsheets_are_understood(string csv)
    {
        var (admin, id) = await Group();
        Assert.Equal(1, await admin.ImportedCount(id, csv));
        var contact = (await admin.Contacts(id)).Single(c => !c.IsMember);
        Assert.Equal(("रवि कुमार", "+919876543210", "ravi@x.in"), (contact.Name, contact.Phone, contact.Email));
        Assert.Equal(["lights", "sound"], contact.Tags);
    }

    [Fact]
    public async Task Preview_explains_every_row_and_saves_nothing()
    {
        var (admin, id) = await Group();
        await admin.CreateContact(id, "Asha", "98765 00000");
        const string csv = """
            Name,Phone,Email,Notes,Shoe size
            Ravi,98765 43210,,"Two
            lines",9
            Asha R,9876500000,,,
            Ravi K,+919876543210,,,
            Meera,9.19877E+11,,,
            Kabir,ask him,,,
            ,98765 11111,,,
            Zoya,,zoya at home,,
            ASHA,,,,
            Farhan,,,,
            """;

        var preview = await admin.PreviewImport(id, csv);

        Assert.Equal(["Shoe size"], preview.IgnoredColumns);
        Assert.Equal(
            [
                (2, ImportRowStatus.New), (4, ImportRowStatus.Skipped), (5, ImportRowStatus.Skipped), (6, ImportRowStatus.Problem),
                (7, ImportRowStatus.Problem), (8, ImportRowStatus.Problem), (9, ImportRowStatus.Problem),
                (10, ImportRowStatus.Skipped), (11, ImportRowStatus.New),
            ],
            preview.Rows.Select(r => (r.Line, r.Status)));
        Assert.All(preview.Rows, r => Assert.Equal(r.Status == ImportRowStatus.New, r.Reason is null));
        Assert.Contains("shortened", preview.Rows.Single(r => r.Name == "Meera").Reason);
        Assert.Equal(2, (await admin.Contacts(id)).Count);

        Assert.Equal(2, await admin.ImportedCount(id, csv));
        Assert.Equal("Two\nlines", (await admin.Contacts(id)).Single(c => c.Name == "Ravi").Note?.ReplaceLineEndings("\n"));
        Assert.Equal(0, await admin.ImportedCount(id, csv));
        Assert.Equal(4, (await admin.Contacts(id)).Count);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("  \n ", "")]
    [InlineData("Phone,Email\n9876543210,a@x.in", "name column")]
    [InlineData("Name,Phone", "no rows")]
    public async Task Unusable_files_are_explained(string csv, string reason)
    {
        var (admin, id) = await Group();
        foreach (var preview in new[] { true, false })
        {
            var response = await admin.Import(id, csv, preview);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains(reason, await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task Size_is_limited()
    {
        var (admin, id) = await Group();
        string Rows(int from, int count) => "Name\n" + string.Join('\n', Enumerable.Range(from, count).Select(i => $"Person {i}"));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Import(id, Rows(0, 1001))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Import(id, "Name\n" + new string('x', 1_000_000))).StatusCode);

        // With the admin's own contact, a second thousand would make 2001.
        Assert.Equal(1000, await admin.ImportedCount(id, Rows(0, 1000)));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Import(id, Rows(1000, 1000))).StatusCode);
        Assert.Equal(999, await admin.ImportedCount(id, Rows(1000, 999)));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostContact(id, "One more")).StatusCode);
    }

    [Fact]
    public async Task Double_click_imports_once()
    {
        var (admin, id) = await Group();
        const string csv = "Name,Phone\nRavi,9876543210\nMeera,9876543211\nKabir,";
        var counts = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => admin.ImportedCount(id, csv)));
        Assert.Equal([0, 0, 0, 0, 3], counts.Order());
        Assert.Equal(4, (await admin.Contacts(id)).Count);
    }

    private async Task<(HttpClient Admin, Guid Id)> Group()
    {
        var admin = await factory.NewUser("Admin");
        return (admin, await admin.CreateOrganization());
    }
}
