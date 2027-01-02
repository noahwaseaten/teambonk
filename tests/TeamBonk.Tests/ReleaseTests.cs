using TeamBonk.Common;
using Xunit;

namespace TeamBonk.Tests;

public class ReleaseTests
{
    private static string One(string tag, bool beta, string digest = "", bool draft = false) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(beta ? "true" : "false")}},"body":"\"tag_name\": \"v99.0\"","assets":[{"name":"TeamBonk-Server-{{tag.TrimStart('v')}}.zip","digest":"sha256:bad"},{"name":"TeamBonk-{{tag.TrimStart('v')}}.zip","digest":"{{digest}}"}]}""";

    [Fact]
    public void TheNewestOfAListIsFoundInAnyOrder()
    {
        var found = Release.Newest("3.2.4", $"[{One("v3.2.9", true)},{One("v3.2.10", true, "sha256:abc")},{One("v3.2.5", false)}]");
        Assert.Equal("3.2.10", found!.Version);
        Assert.True(found.IsBeta);
        Assert.Equal("abc", found.Checksum);
    }

    [Fact]
    public void NothingNewerIsNull()
    {
        Assert.Null(Release.Newest("3.2.4", One("v3.2.4", false)));
        Assert.Null(Release.Newest("3.2.4", $"[{One("v3.1.2", false)},{One("v3.3.0", false, draft: true)}]"));
        Assert.Null(Release.Newest("3.2.4", "[]"));
        Assert.Null(Release.Newest("3.2.4", "{\"message\":\"rate limit\"}"));
    }

    [Fact]
    public void ThunderstoreAnswersWithItsLatest()
    {
        var found = Release.Newest("3.1.2", """{"name":"TeamBonk","latest":{"version_number":"3.2.4","name":"TeamBonk"}}""");
        Assert.Equal("3.2.4", found!.Version);
        Assert.Equal("", found.Checksum);
    }

    [Fact]
    public void AReportHasNothingPrivateInIt()
    {
        var log = new[]
        {
            "[Info   :  TeamBonk] joined from 203.0.113.20:27015 and 2001:db8:b5bf:ffff:1::7 with TB-ABCD-EFGH-1234",
            @"[Warning:  TeamBonk] C:\Users\Jane Doe\AppData\x.log was missing for Robin 1",
            @"[Warning:  TeamBonk] C:\Users\Jane Doe\AppData\x.log was missing for Robin 2",
            "[Info   :  TeamBonk] account 76561198000000001 at 15:51:09, Robins stays",
        };
        var report = ProblemReport.Make("TeamBonk 3.2.5", log, new[] { "Robin", "" });
        foreach (var secret in new[] { "203.0.113", "2001:db8", "TB-ABCD", "Jane", "7656119", "Robin " })
        {
            Assert.DoesNotContain(secret, report);
        }

        Assert.Contains("2x [Warning", report);
        Assert.Contains("15:51:09, Robins stays", report);
    }

    [Fact]
    public void ExceptionsAreCountedOnceEach()
    {
        var unity = new[] { "NullReferenceException: x", "  at Enemy.Tick ()", "", "other", "NullReferenceException: x", "  at Enemy.Tick ()", "" };
        var report = ProblemReport.Make("x", new[] { "[Debug  :DobbyDetour] noise" }, System.Array.Empty<string>(), unity);
        Assert.Contains("2x NullReferenceException: x\n  at Enemy.Tick ()", report);
        Assert.DoesNotContain("noise", report);
        Assert.DoesNotContain("other", report);
    }

    [Fact]
    public void ALongLogKeepsItsEnd()
    {
        var log = new string[20_000];
        for (var i = 0; i < log.Length; i++)
        {
            log[i] = $"[Info   :  TeamBonk] line {i}";
        }

        var report = ProblemReport.Make("x", log, System.Array.Empty<string>());
        Assert.InRange(report.Length, ProblemReport.Longest - 200, ProblemReport.Longest);
        Assert.EndsWith("line 19999", report);
    }
}
