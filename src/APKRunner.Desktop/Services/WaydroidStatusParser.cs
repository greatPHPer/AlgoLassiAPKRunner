namespace APKRunner.Desktop.Services;

public static class WaydroidStatusParser
{
    public static string? GetValue(string statusOutput, string key)
    {
        ArgumentNullException.ThrowIfNull(statusOutput);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        foreach (var line in statusOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf(':');
            if (separator < 0)
            {
                continue;
            }

            var name = line[..separator].Trim();
            if (name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[(separator + 1)..].Trim();
                return string.IsNullOrWhiteSpace(value) ? null : value;
            }
        }

        return null;
    }
}
