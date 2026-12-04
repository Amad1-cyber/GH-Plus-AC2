using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MODAC2
{
    /// <summary>The edition's name: the editor PIN file of a build without Mod-AC2's PIN is kept under it, as the launcher's is.</summary>
    internal static class AppInfo
    {
#if OPEN_EDITION
        public const string Name = "GH+ AC2";
        public const bool ModAc2 = false;
#else
        public const string Name = "MOD-AC2S";
        public const bool ModAc2 = true;
#endif
        public static string Version =>
            typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Replace("+build.", " build ") ?? "";
    }
}

namespace MODAC2.WorldCraftApp
{
    /// <summary>World Craft's look: deep navy, silver text and royal-blue accents, as the MOD-AC2Server Tool's.</summary>
    internal static class Theme
    {
        public static readonly Color NavyColor = Color.FromRgb(11, 20, 38), PanelColor = Color.FromRgb(17, 29, 54), FieldColor = Color.FromRgb(24, 40, 72),
            LineColor = Color.FromRgb(36, 56, 98), RoyalColor = Color.FromRgb(47, 91, 234), SilverColor = Color.FromRgb(217, 222, 232),
            DimColor = Color.FromRgb(150, 164, 192), EmberColor = Color.FromRgb(229, 72, 77), GoldColor = Color.FromRgb(143, 179, 255);
        public static readonly SolidColorBrush Navy = Frozen(NavyColor), Panel = Frozen(PanelColor), Field = Frozen(FieldColor), Line = Frozen(LineColor),
            Royal = Frozen(RoyalColor), Silver = Frozen(SilverColor), Dim = Frozen(DimColor), Ember = Frozen(EmberColor), Gold = Frozen(GoldColor);

        private static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static void Apply(Application app)
        {
            var r = app.Resources;
            r[SystemColors.WindowBrushKey] = Field; r[SystemColors.ControlBrushKey] = Panel; r[SystemColors.ControlTextBrushKey] = Silver;
            r[SystemColors.WindowTextBrushKey] = Silver; r[SystemColors.HighlightBrushKey] = Royal; r[SystemColors.HighlightTextBrushKey] = Silver;
            r[SystemColors.InactiveSelectionHighlightBrushKey] = Line; r[SystemColors.InactiveSelectionHighlightTextBrushKey] = Silver;
            r[SystemColors.GrayTextBrushKey] = Dim;
            Style For<T>(params (DependencyProperty P, object V)[] setters)
            {
                var s = new Style(typeof(T));
                foreach (var (p, v) in setters) s.Setters.Add(new Setter(p, v));
                r[typeof(T)] = s; return s;
            }
            For<Window>((Control.BackgroundProperty, Navy), (Control.ForegroundProperty, Silver), (Control.FontFamilyProperty, new FontFamily("Segoe UI")),
                (Control.FontSizeProperty, 12.5));
            // No implicit TextBlock style: at application level it would also colour the text WPF makes inside drop-downs (silver on white).
            For<Label>((Control.ForegroundProperty, Silver));
            For<TextBox>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver), (Control.BorderBrushProperty, Line),
                (TextBox.CaretBrushProperty, Silver), (Control.PaddingProperty, new Thickness(4, 2, 4, 2)));
            For<PasswordBox>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver), (Control.BorderBrushProperty, Line),
                (Control.PaddingProperty, new Thickness(4, 3, 4, 3)));
            For<Button>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver), (Control.BorderBrushProperty, Royal),
                (Control.PaddingProperty, new Thickness(10, 4, 10, 4)), (FrameworkElement.MarginProperty, new Thickness(2)),
                (Control.TemplateProperty, Flat(typeof(Button))));
            For<System.Windows.Controls.Primitives.ToggleButton>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver),
                (Control.BorderBrushProperty, Line), (Control.PaddingProperty, new Thickness(10, 4, 10, 4)), (FrameworkElement.MarginProperty, new Thickness(2)),
                (Control.TemplateProperty, Flat(typeof(System.Windows.Controls.Primitives.ToggleButton))));
            For<CheckBox>((Control.ForegroundProperty, Silver), (FrameworkElement.MarginProperty, new Thickness(4, 4, 4, 4)));
            For<ComboBox>((Control.MarginProperty, new Thickness(2)), (Control.ForegroundProperty, Navy)); // dark text on the light box
            For<ListBox>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver), (Control.BorderBrushProperty, Line));
            For<TreeView>((Control.BackgroundProperty, Field), (Control.ForegroundProperty, Silver), (Control.BorderBrushProperty, Line));
            For<TreeViewItem>((Control.ForegroundProperty, Silver));
            For<TabControl>((Control.BackgroundProperty, Panel), (Control.BorderBrushProperty, Line));
            For<TabItem>((Control.ForegroundProperty, Silver), (Control.TemplateProperty, Tab()));
            For<GroupBox>((Control.ForegroundProperty, Gold), (Control.BorderBrushProperty, Line), (FrameworkElement.MarginProperty, new Thickness(4)));
        }

        /// <summary>A flat button: its own background and border, royal blue when pressed or checked, a lighter border under the mouse.</summary>
        private static ControlTemplate Flat(Type type)
        {
            var border = new FrameworkElementFactory(typeof(Border), "Chrome");
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            var template = new ControlTemplate(type) { VisualTree = border };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, Gold, "Chrome")); template.Triggers.Add(hover);
            var pressed = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, Royal, "Chrome")); template.Triggers.Add(pressed);
            if (type == typeof(System.Windows.Controls.Primitives.ToggleButton))
            {
                var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
                on.Setters.Add(new Setter(Border.BackgroundProperty, Royal, "Chrome")); template.Triggers.Add(on);
            }
            var off = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            off.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "Chrome")); template.Triggers.Add(off);
            return template;
        }

        /// <summary>A tab header: navy, royal blue when chosen, silver text.</summary>
        private static ControlTemplate Tab()
        {
            var border = new FrameworkElementFactory(typeof(Border), "Chrome");
            border.SetValue(Border.BackgroundProperty, Field);
            border.SetValue(Border.BorderBrushProperty, Line);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1, 1, 1, 0));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3, 3, 0, 0));
            border.SetValue(Border.PaddingProperty, new Thickness(10, 4, 10, 4));
            border.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 2, 0));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            border.AppendChild(content);
            var template = new ControlTemplate(typeof(TabItem)) { VisualTree = border };
            var chosen = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            chosen.Setters.Add(new Setter(Border.BackgroundProperty, Royal, "Chrome")); template.Triggers.Add(chosen);
            return template;
        }

        public static TextBlock Heading(string text) => new() { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Gold, Margin = new(4, 6, 4, 4) };
        public static TextBlock Note(string text) => new() { Text = text, Foreground = Dim, TextWrapping = TextWrapping.Wrap, Margin = new(4, 2, 4, 6) };
        public static Button Button(string text, RoutedEventHandler click, string? tip = null)
        { var b = new Button { Content = text, ToolTip = tip }; b.Click += click; return b; }
    }
}
