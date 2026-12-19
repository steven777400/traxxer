using Android.Content;
using Android.OS;
using Android.Util;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IVibrationService"/> that vibrates with <see cref="VibrationAttributesUsageType.Alarm"/> so the buzz
/// still fires while the screen is off / app is backgrounded and when Do Not Disturb allows alarms (the Android
/// default), without requesting Do Not Disturb policy access or any permission beyond <c>VIBRATE</c>.
/// </summary>
public sealed class AndroidVibrationService : IVibrationService
{
    const string LogTag = "Traxxer2";
    const int MaxAmplitude = 255;

    public void Vibrate(VibrationPattern pattern)
    {
        if (pattern is null || pattern.Pulses.Count == 0)
            return;

        var timings = new long[pattern.Pulses.Count];
        var amplitudes = new int[pattern.Pulses.Count];
        var hasOnPulse = false;

        for (var i = 0; i < pattern.Pulses.Count; i++)
        {
            var milliseconds = (long)pattern.Pulses[i].TotalMilliseconds;
            if (milliseconds < 0)
                return;

            timings[i] = milliseconds;
            var isOn = (i % 2) == 0;
            amplitudes[i] = isOn && milliseconds > 0 ? MaxAmplitude : 0;
            if (amplitudes[i] > 0)
                hasOnPulse = true;
        }

        if (!hasOnPulse)
            return;

        try
        {
            var context = Platform.AppContext;
            if (context.GetSystemService(Context.VibratorManagerService) is not VibratorManager manager)
                return;

            var vibrator = manager.DefaultVibrator;
            if (!vibrator.HasVibrator)
                return;

            var effect = BuildEffect(vibrator, timings, amplitudes);
            var attributes = VibrationAttributes.CreateForUsage((int)VibrationAttributesUsageType.Alarm)!;
            vibrator.Vibrate(effect, attributes);
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not vibrate device: {ex}");
        }
    }

    static VibrationEffect BuildEffect(Vibrator vibrator, long[] timings, int[] amplitudes)
    {
        if (timings.Length == 1)
        {
            var amplitude = vibrator.HasAmplitudeControl ? amplitudes[0] : VibrationEffect.DefaultAmplitude;
            return VibrationEffect.CreateOneShot(timings[0], amplitude)!;
        }

        if (vibrator.HasAmplitudeControl)
            return VibrationEffect.CreateWaveform(timings, amplitudes, repeat: -1)!;

        // Without amplitude control, CreateWaveform(long[], int) treats index 0 as an initial off-delay,
        // followed by alternating on/off durations.
        var fallbackTimings = new long[timings.Length + 1];
        Array.Copy(timings, 0, fallbackTimings, 1, timings.Length);
        return VibrationEffect.CreateWaveform(fallbackTimings, repeat: -1)!;
    }
}
