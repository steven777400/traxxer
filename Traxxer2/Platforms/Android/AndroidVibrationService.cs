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

    public void Vibrate(TimeSpan duration)
    {
        var milliseconds = (long)duration.TotalMilliseconds;
        if (milliseconds <= 0)
            return;

        try
        {
            var context = Platform.AppContext;
            if (context.GetSystemService(Context.VibratorManagerService) is not VibratorManager manager)
                return;

            var vibrator = manager.DefaultVibrator;
            if (!vibrator.HasVibrator)
                return;

            var effect = VibrationEffect.CreateOneShot(milliseconds, VibrationEffect.DefaultAmplitude)!;
            var attributes = VibrationAttributes.CreateForUsage((int)VibrationAttributesUsageType.Alarm)!;
            vibrator.Vibrate(effect, attributes);
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not vibrate device: {ex}");
        }
    }
}
