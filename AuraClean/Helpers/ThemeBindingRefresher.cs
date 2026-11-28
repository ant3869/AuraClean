using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AuraClean.Helpers;

/// <summary>
/// Marks a value converter whose output depends on the current theme (it returns a theme brush or
/// a palette color). Bindings that use one are re-run after a runtime theme switch.
/// </summary>
public interface IThemeAwareConverter;

/// <summary>
/// A converter returns a brush once, when its binding updates; a theme switch alone never re-runs it,
/// so the old theme's color would stay on screen. This walks the open windows and refreshes exactly
/// the color bindings that go through an <see cref="IThemeAwareConverter"/>.
/// </summary>
public static class ThemeBindingRefresher
{
    private static readonly DependencyProperty[] ColorProperties =
    [
        Control.ForegroundProperty, Control.BackgroundProperty, Control.BorderBrushProperty,
        TextBlock.ForegroundProperty, TextBlock.BackgroundProperty, TextElement.ForegroundProperty,
        Border.BackgroundProperty, Border.BorderBrushProperty, Panel.BackgroundProperty,
        Shape.FillProperty, Shape.StrokeProperty,
    ];

    public static void RefreshOpenWindows()
    {
        if (Application.Current is not { } app)
            return;
        foreach (Window window in app.Windows)
            Refresh(window);
    }

    private static void Refresh(DependencyObject node)
    {
        foreach (var property in ColorProperties)
        {
            var expression = BindingOperations.GetBindingExpressionBase(node, property);
            if (expression is BindingExpression { ParentBinding.Converter: IThemeAwareConverter } or
                MultiBindingExpression { ParentMultiBinding.Converter: IThemeAwareConverter })
                expression.UpdateTarget();
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            Refresh(VisualTreeHelper.GetChild(node, i));
    }
}
