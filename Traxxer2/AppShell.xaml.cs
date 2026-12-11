using Traxxer2.Core.Navigation;

namespace Traxxer2
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();

            Routing.RegisterRoute(AppRoutes.ComingSoon, typeof(ComingSoonPage));
            Routing.RegisterRoute(AppRoutes.Calendar, typeof(CalendarPage));
            Routing.RegisterRoute(AppRoutes.About, typeof(AboutPage));
        }
    }
}
