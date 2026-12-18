using Microsoft.Maui.Handlers;

#if ANDROID
using Android.Util;
using Android.Widget;
using AndroidX.Core.Widget;
#endif

namespace Traxxer2.Controls
{
    /// <summary>
    /// Attached property that lets a <see cref="Label"/> shrink its font size down to <see cref="MinFontSizeProperty"/>
    /// (in unscaled dp) when its text would otherwise overflow or wrap inside its column. At normal system font sizes
    /// the text already fits at its declared <see cref="Label.FontSize"/> so appearance is unchanged; at large
    /// accessibility font sizes it scales up as far as the available width allows without splitting values across lines.
    /// </summary>
    public static class AutoFitText
    {
        public static readonly BindableProperty MinFontSizeProperty = BindableProperty.CreateAttached(
            "MinFontSize",
            typeof(double),
            typeof(AutoFitText),
            0d,
            propertyChanged: OnMinFontSizeChanged);

        public static double GetMinFontSize(BindableObject view) => (double)view.GetValue(MinFontSizeProperty);

        public static void SetMinFontSize(BindableObject view, double value) => view.SetValue(MinFontSizeProperty, value);

        /// <summary>Hooks into <see cref="LabelHandler.Mapper"/> so auto-sizing stays configured when font or wrapping properties change.</summary>
        public static void Configure()
        {
#if ANDROID
            LabelHandler.Mapper.AppendToMapping(MinFontSizeProperty.PropertyName, Apply);
            LabelHandler.Mapper.AppendToMapping(nameof(ILabel.Font), Apply);
            LabelHandler.Mapper.AppendToMapping(nameof(Label.MaxLines), Apply);
            LabelHandler.Mapper.AppendToMapping(nameof(Label.LineBreakMode), Apply);
#endif
        }

        static void OnMinFontSizeChanged(BindableObject bindable, object oldValue, object newValue)
        {
            if (bindable is Label label)
                label.Handler?.UpdateValue(MinFontSizeProperty.PropertyName);
        }

#if ANDROID
        static void Apply(ILabelHandler handler, ILabel view)
        {
            if (view is not Label label || handler.PlatformView is not TextView textView)
                return;

            var minFontSize = GetMinFontSize(label);
            if (minFontSize <= 0)
            {
                if (TextViewCompat.GetAutoSizeTextType(textView) != TextViewCompat.AutoSizeTextTypeNone)
                    TextViewCompat.SetAutoSizeTextTypeWithDefaults(textView, TextViewCompat.AutoSizeTextTypeNone);
                return;
            }

            var metrics = textView.Resources?.DisplayMetrics;
            if (metrics is null)
                return;

            var maxFontSize = (float)(label.FontSize > 0 ? label.FontSize : 14d);
            var maxUnit = label.FontAutoScalingEnabled ? ComplexUnitType.Sp : ComplexUnitType.Dip;
            var maxPx = (int)Math.Ceiling(TypedValue.ApplyDimension(maxUnit, maxFontSize, metrics));
            var minPx = Math.Max(1, (int)Math.Floor(TypedValue.ApplyDimension(ComplexUnitType.Dip, (float)minFontSize, metrics)));

            var maxLines = label.MaxLines > 0 ? label.MaxLines : 1;

            // Android's TextView auto-sizer ignores the view's width when horizontal scrolling is enabled (e.g. via
            // SetSingleLine(true)), so disable it while keeping MaxLines and any Ellipsize truncation intact.
            textView.SetSingleLine(false);
            textView.SetHorizontallyScrolling(false);
            textView.SetMaxLines(maxLines);

            if (maxPx <= minPx)
            {
                if (TextViewCompat.GetAutoSizeTextType(textView) != TextViewCompat.AutoSizeTextTypeNone)
                    TextViewCompat.SetAutoSizeTextTypeWithDefaults(textView, TextViewCompat.AutoSizeTextTypeNone);
                return;
            }

            TextViewCompat.SetAutoSizeTextTypeUniformWithConfiguration(
                textView,
                minPx,
                maxPx,
                1,
                (int)ComplexUnitType.Px);
        }
#endif
    }
}
