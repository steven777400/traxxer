using Traxxer2.Core.ViewModels;

namespace Traxxer2.Controls
{
    /// <summary>Picks the history list template: a section heading or a walk row.</summary>
    public sealed class HistoryItemTemplateSelector : DataTemplateSelector
    {
        public DataTemplate? HeaderTemplate { get; set; }

        public DataTemplate? WalkTemplate { get; set; }

        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
            (item is HistoryGroupHeader ? HeaderTemplate : WalkTemplate)
            ?? throw new InvalidOperationException("Both history templates must be set.");
    }
}
