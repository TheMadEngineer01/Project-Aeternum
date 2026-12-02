using System;
using System.Globalization;

namespace NewIEMod.Core
{
    public static class ConsolePolicy
    {
        // Validate the entire time jump before either the world or stronghold clock changes.
        public static bool TryTimeAdvance(string value, bool days, int hoursPerDay,
            int minutesPerHour, int secondsPerMinute, int currentTotalSeconds,
            out int hours, out int seconds)
        {
            hours = seconds = 0;
            int units;
            if (String.IsNullOrWhiteSpace(value)
                || !Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out units)
                || units <= 0 || hoursPerDay <= 0 || minutesPerHour <= 0 || secondsPerMinute <= 0
                || currentTotalSeconds < 0) return false;
            try
            {
                long requestedHours = checked((long)units * (days ? hoursPerDay : 1));
                long requestedSeconds = checked(checked(requestedHours * minutesPerHour) * secondsPerMinute);
                long resultingSeconds = checked((long)currentTotalSeconds + requestedSeconds);
                if (requestedHours > Int32.MaxValue || requestedSeconds > Int32.MaxValue || resultingSeconds > Int32.MaxValue)
                    return false;
                hours = (int)requestedHours;
                seconds = (int)requestedSeconds;
                return true;
            }
            catch (OverflowException) { return false; }
        }
    }
}
