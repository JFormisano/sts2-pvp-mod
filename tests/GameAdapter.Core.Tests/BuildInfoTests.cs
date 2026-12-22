using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class BuildInfoTests
{
    private static readonly Guid A = Guid.Parse("3fa9c100-0000-0000-0000-000000000000");

    [Fact]
    public void Names_version_commit_and_dll() =>
        Assert.Equal("0.4.0-7be2e1d.3fa9c1", BuildInfo.Format("0.4.0+7be2e1d0123456789", A));

    [Fact]
    public void Same_commit_with_other_code_is_another_build() =>
        Assert.NotEqual(BuildInfo.Format("0.4.0+7be2e1d0", A), BuildInfo.Format("0.4.0+7be2e1d0", Guid.NewGuid()));

    [Theory]
    [InlineData("0.4.0", "0.4.0-nogit.3fa9c1")]
    [InlineData(null, "0.0.0-nogit.3fa9c1")]
    public void Builds_outside_git_still_get_an_id(string? informational, string expected) =>
        Assert.Equal(expected, BuildInfo.Format(informational, A));

    [Fact]
    public void Reads_the_running_assembly() =>
        Assert.EndsWith("." + typeof(BuildInfo).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..6], BuildInfo.Id);
}
