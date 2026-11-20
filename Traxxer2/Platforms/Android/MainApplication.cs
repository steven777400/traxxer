using Android.App;
using Android.OS;
using Android.Runtime;

namespace Traxxer2
{
    [Application]
    public class MainApplication : MauiApplication
    {
        public MainApplication(IntPtr handle, JniHandleOwnership ownership)
            : base(handle, ownership)
        {
        }

        public override void OnCreate()
        {
#if DEBUG
            StrictMode.SetThreadPolicy(
                new StrictMode.ThreadPolicy.Builder()
                    .DetectAll()
                    .PenaltyLog() // Logs stack trace to Visual Studio Output window; 
                    //.PenaltyDeath() // Crashes the app; useful for debugging, but not recommended for production.
                    .PenaltyFlashScreen()
                    .Build()!
            );
#endif
            base.OnCreate();
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}
