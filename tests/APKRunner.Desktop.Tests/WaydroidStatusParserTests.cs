using APKRunner.Desktop.Services;
using Xunit;

namespace APKRunner.Desktop.Tests;

public sealed class WaydroidStatusParserTests
{
    [Fact]
    public void ReadsContainerAndSessionStates()
    {
        const string output = """
            Session: RUNNING
            Container: RUNNING
            Vendor type: MAINLINE
            IP address: 192.168.240.112
            """;

        Assert.Equal("RUNNING", WaydroidStatusParser.GetValue(output, "Container"));
        Assert.Equal("RUNNING", WaydroidStatusParser.GetValue(output, "Session"));
    }

    [Fact]
    public void IgnoresCaseAndWhitespaceInFieldName()
    {
        Assert.Equal("STOPPED", WaydroidStatusParser.GetValue(" session : STOPPED\n", "Session"));
    }

    [Fact]
    public void ReturnsNullWhenFieldIsMissing()
    {
        Assert.Null(WaydroidStatusParser.GetValue("Session: STOPPED\n", "Container"));
    }
}
