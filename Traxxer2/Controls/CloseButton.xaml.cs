using System.Windows.Input;

namespace Traxxer2.Controls
{
    /// <summary>
    /// The round close (X) button shared by the pages that can be dismissed, such as the saved-walk view and the calendar.
    /// It draws only the button: place it with the usual layout options (e.g. top right, with a margin). Bind
    /// <see cref="Command"/> to whatever closes the page, and set <see cref="Description"/> when "Close" is not clear
    /// enough for screen readers.
    /// </summary>
    public partial class CloseButton : ContentView
    {
        const string DefaultDescription = "Close";

        public static readonly BindableProperty CommandProperty = BindableProperty.Create(
            nameof(Command),
            typeof(ICommand),
            typeof(CloseButton),
            propertyChanged: (bindable, _, newValue) => ((CloseButton)bindable).button.Command = newValue as ICommand);

        public static readonly BindableProperty DescriptionProperty = BindableProperty.Create(
            nameof(Description),
            typeof(string),
            typeof(CloseButton),
            DefaultDescription,
            propertyChanged: (bindable, _, newValue) =>
                SemanticProperties.SetDescription(((CloseButton)bindable).button, newValue as string ?? DefaultDescription));

        public CloseButton()
        {
            InitializeComponent();

            SemanticProperties.SetDescription(button, DefaultDescription);
        }

        /// <summary>Runs when the button is tapped.</summary>
        public ICommand? Command
        {
            get => (ICommand?)GetValue(CommandProperty);
            set => SetValue(CommandProperty, value);
        }

        /// <summary>What screen readers announce for the button.</summary>
        public string Description
        {
            get => (string)GetValue(DescriptionProperty);
            set => SetValue(DescriptionProperty, value);
        }
    }
}
