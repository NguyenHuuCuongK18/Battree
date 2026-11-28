namespace Battree.Core;

public static class PollingInterval
{
    public const int DefaultSeconds = 60;
    public const int MinimumSeconds = 5;
    public const int MaximumSeconds = 86400;
    public static int Normalize(int seconds) => seconds is >= MinimumSeconds and <= MaximumSeconds
        ? seconds : DefaultSeconds;
    public static string Label(int seconds) => seconds % 3600 == 0 ? $"{seconds / 3600} h"
        : seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds} sec";
}
