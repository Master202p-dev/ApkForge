using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ApkForge
{
    public static class Dialogs
    {
        public sealed class NewProjectResult
        {
            public string AppName;
            public string TemplateKey;
        }

        public static NewProjectResult ShowNewProjectDialog(Window owner, bool isDark)
        {
            NewProjectResult result = null;
            Window dlg = CreateStyledDialog(owner, Lang.T("NewProjectTitle"), 420, 290, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            body.Children.Add(MakeLabel(Lang.T("AppName"), isDark));
            TextBox tbName = MakeTextBox("My WebApp", isDark);
            tbName.Margin = new Thickness(0, 0, 0, 14);
            body.Children.Add(tbName);

            body.Children.Add(MakeLabel(Lang.T("TemplateLabel"), isDark));
            ComboBox cbTpl = new ComboBox
            {
                Height = 36,
                Margin = new Thickness(0, 0, 0, 18),
                FontSize = 13.5,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            var items = new KeyValuePair<string, string>[]
            {
                new KeyValuePair<string, string>("blank", Lang.T("TplBlank")),
                new KeyValuePair<string, string>("clicker", Lang.T("TplClicker")),
                new KeyValuePair<string, string>("calc", Lang.T("TplCalc")),
                new KeyValuePair<string, string>("notes", Lang.T("TplNotes")),
                new KeyValuePair<string, string>("timer", Lang.T("TplTimer")),
                new KeyValuePair<string, string>("url", Lang.T("TplUrl"))
            };
            foreach (var it in items)
            {
                cbTpl.Items.Add(new ComboBoxItem { Content = it.Value, Tag = it.Key });
            }
            cbTpl.SelectedIndex = 0;
            body.Children.Add(cbTpl);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bCancel = MakeDialogBtn(Lang.T("Cancel"), false, isDark);
            bCancel.Margin = new Thickness(0, 0, 8, 0);
            bCancel.Click += delegate { dlg.DialogResult = false; dlg.Close(); };

            Button bOk = MakeDialogBtn(Lang.T("Create"), true, isDark);
            bOk.Click += delegate
            {
                string nm = (tbName.Text ?? "").Trim();
                if (string.IsNullOrEmpty(nm)) nm = "My WebApp";
                ComboBoxItem sel = cbTpl.SelectedItem as ComboBoxItem;
                result = new NewProjectResult
                {
                    AppName = nm,
                    TemplateKey = sel != null ? (string)sel.Tag : "blank"
                };
                dlg.DialogResult = true;
                dlg.Close();
            };

            btns.Children.Add(bCancel);
            btns.Children.Add(bOk);
            body.Children.Add(btns);

            dlg.Loaded += delegate { tbName.Focus(); tbName.SelectAll(); };
            dlg.ShowDialog();
            return result;
        }

        public static string ShowPrompt(Window owner, string title, string label, string initialValue, bool isDark)
        {
            string res = null;
            Window dlg = CreateStyledDialog(owner, title, 400, 210, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            body.Children.Add(MakeLabel(label, isDark));
            TextBox tb = MakeTextBox(initialValue ?? "", isDark);
            tb.Margin = new Thickness(0, 0, 0, 18);
            body.Children.Add(tb);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bCancel = MakeDialogBtn(Lang.T("Cancel"), false, isDark);
            bCancel.Margin = new Thickness(0, 0, 8, 0);
            bCancel.Click += delegate { dlg.Close(); };
            Button bOk = MakeDialogBtn("OK", true, isDark);
            bOk.Click += delegate { res = (tb.Text ?? "").Trim(); dlg.Close(); };
            btns.Children.Add(bCancel);
            btns.Children.Add(bOk);
            body.Children.Add(btns);

            dlg.Loaded += delegate { tb.Focus(); tb.SelectAll(); };
            dlg.ShowDialog();
            return res;
        }

        public static bool ShowConfirm(Window owner, string title, string message, bool isDark)
        {
            bool confirmed = false;
            Window dlg = CreateStyledDialog(owner, title, 400, 200, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            TextBlock tb = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13.5,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(226, 236, 233) : Color.FromRgb(30, 42, 38)),
                Margin = new Thickness(0, 4, 0, 20)
            };
            body.Children.Add(tb);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bCancel = MakeDialogBtn(Lang.T("Cancel"), false, isDark);
            bCancel.Margin = new Thickness(0, 0, 8, 0);
            bCancel.Click += delegate { dlg.Close(); };
            Button bOk = MakeDialogBtn("OK", true, isDark);
            bOk.Click += delegate { confirmed = true; dlg.Close(); };
            btns.Children.Add(bCancel);
            btns.Children.Add(bOk);
            body.Children.Add(btns);

            dlg.ShowDialog();
            return confirmed;
        }

        public static bool ShowTelemetryConsentDialog(Window owner, bool isDark)
        {
            bool accepted = false;
            Window dlg = CreateStyledDialog(owner, Lang.T("ConsentTitle"), 500, 290, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            TextBlock desc = new TextBlock
            {
                Text = Lang.T("ConsentDesc"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13.2,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(230, 240, 236) : Color.FromRgb(20, 34, 29)),
                Margin = new Thickness(0, 2, 0, 12)
            };
            body.Children.Add(desc);

            CheckBox chk = new CheckBox
            {
                Content = Lang.T("TelemetryToggle"),
                IsChecked = false, // Strict Opt-In: ALWAYS OFF by default!
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(242, 247, 245) : Color.FromRgb(17, 26, 23)),
                Margin = new Thickness(0, 2, 0, 6)
            };
            body.Children.Add(chk);

            TextBlock sub = new TextBlock
            {
                Text = Lang.T("TelemetrySub"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(156, 179, 171) : Color.FromRgb(71, 94, 86)),
                Margin = new Thickness(22, 0, 0, 14)
            };
            body.Children.Add(sub);

            DockPanel foot = new DockPanel { LastChildFill = false };
            Button bWhat = MakeDialogBtn(Lang.T("TelemetryWhatSent"), false, isDark);
            bWhat.Click += delegate
            {
                ShowJsonPreviewDialog(dlg, Lang.T("TelemetryPreviewTitle"), TelemetryClient.BuildSampleJson(), isDark);
            };
            DockPanel.SetDock(bWhat, Dock.Left);
            foot.Children.Add(bWhat);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button bOk = MakeDialogBtn(Lang.T("ConsentSave"), true, isDark);
            bOk.Click += delegate
            {
                accepted = chk.IsChecked == true;
                dlg.DialogResult = true;
                dlg.Close();
            };
            rightBtns.Children.Add(bOk);
            DockPanel.SetDock(rightBtns, Dock.Right);
            foot.Children.Add(rightBtns);
            body.Children.Add(foot);

            dlg.Loaded += delegate { dlg.Activate(); };
            dlg.ShowDialog();
            return accepted;
        }

        public static void ShowJsonPreviewDialog(Window owner, string title, string json, bool isDark)
        {
            Window dlg = CreateStyledDialog(owner, title, 520, 420, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            TextBox tb = new TextBox
            {
                Text = FormatJsonPretty(json),
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Height = 278,
                Padding = new Thickness(12),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Margin = new Thickness(0, 0, 0, 14),
                Background = new SolidColorBrush(isDark ? Color.FromRgb(11, 17, 16) : Color.FromRgb(242, 246, 244)),
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(220, 236, 230) : Color.FromRgb(17, 26, 23)),
                BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(42, 255, 255, 255) : Color.FromArgb(40, 17, 26, 23)),
                BorderThickness = new Thickness(1)
            };
            body.Children.Add(tb);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bCopy = MakeDialogBtn(Lang.T("CopySha").Replace("SHA-256", "JSON"), false, isDark);
            bCopy.Margin = new Thickness(0, 0, 8, 0);
            bCopy.Click += delegate { try { Clipboard.SetText(tb.Text); } catch { } };
            Button bOk = MakeDialogBtn("OK", true, isDark);
            bOk.Click += delegate { dlg.Close(); };
            btns.Children.Add(bCopy);
            btns.Children.Add(bOk);
            body.Children.Add(btns);
            dlg.ShowDialog();
        }

        public static void ShowCrashDialog(string reportJson, bool isDark)
        {
            Window dlg = CreateStyledDialog(null, Lang.T("CrashTitle"), 480, 250, isDark);
            StackPanel body = (StackPanel)dlg.Tag;

            TextBlock sub = new TextBlock
            {
                Text = Lang.T("CrashSub"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(200, 218, 212) : Color.FromRgb(30, 42, 38)),
                Margin = new Thickness(0, 2, 0, 12)
            };
            body.Children.Add(sub);

            TextBlock status = new TextBlock
            {
                Text = "",
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153)),
                Margin = new Thickness(0, 0, 0, 14)
            };
            body.Children.Add(status);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bJson = MakeDialogBtn(Lang.T("CrashViewJson"), false, isDark);
            bJson.Margin = new Thickness(0, 0, 8, 0);
            bJson.Click += delegate { ShowJsonPreviewDialog(dlg, Lang.T("TelemetryPreviewTitle"), reportJson, isDark); };

            Button bSend = MakeDialogBtn(Lang.T("CrashSend"), true, isDark);
            bSend.Margin = new Thickness(0, 0, 8, 0);
            bSend.Click += delegate
            {
                bSend.IsEnabled = false;
                bool ok = TelemetryClient.SendReportNow(reportJson);
                status.Text = ok ? Lang.T("CrashSentOk") : Lang.T("CrashSentFail");
            };

            Button bClose = MakeDialogBtn(Lang.T("CrashClose"), false, isDark);
            bClose.Click += delegate { dlg.Close(); };

            btns.Children.Add(bJson);
            btns.Children.Add(bSend);
            btns.Children.Add(bClose);
            body.Children.Add(btns);
            dlg.ShowDialog();
        }

        private static string FormatJsonPretty(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "{}";
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            int indent = 0;
            bool inStr = false;
            bool esc = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                if (esc) { sb.Append(c); esc = false; continue; }
                if (c == '\\' && inStr) { sb.Append(c); esc = true; continue; }
                if (c == '"') { inStr = !inStr; sb.Append(c); continue; }
                if (!inStr)
                {
                    if (c == '{' || c == '[') { sb.Append(c); sb.AppendLine(); indent++; sb.Append(' ', indent * 2); continue; }
                    if (c == '}' || c == ']') { sb.AppendLine(); indent = Math.Max(0, indent - 1); sb.Append(' ', indent * 2); sb.Append(c); continue; }
                    if (c == ',') { sb.Append(c); sb.AppendLine(); sb.Append(' ', indent * 2); continue; }
                    if (c == ':') { sb.Append(": "); continue; }
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static Window CreateStyledDialog(Window owner, string title, double width, double height, bool isDark)
        {
            Window dlg = new Window
            {
                Owner = owner,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Width = width,
                Height = height,
                ShowInTaskbar = false
            };

            Border root = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(isDark ? Color.FromRgb(18, 27, 25) : Color.FromRgb(250, 252, 251)),
                BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(36, 17, 26, 23)),
                BorderThickness = new Thickness(1)
            };

            DockPanel dock = new DockPanel();
            Border hdr = new Border
            {
                Height = 44,
                Padding = new Thickness(16, 0, 12, 0),
                Background = Brushes.Transparent,
                BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(20, 0, 0, 0)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            DockPanel.SetDock(hdr, Dock.Top);

            Grid hdrGrid = new Grid();
            hdrGrid.Children.Add(new TextBlock
            {
                Text = title,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(242, 247, 245) : Color.FromRgb(17, 26, 23))
            });

            // Right-aligned Glass Circle Close button (28x28)
            Button btnClose = new Button
            {
                Width = 28,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Focusable = false,
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            Canvas xCan = new Canvas { Width = 12, Height = 12 };
            xCan.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 3.2,3.2 L 8.8,8.8 M 8.8,3.2 L 3.2,8.8"),
                Stroke = new SolidColorBrush(isDark ? Color.FromRgb(214, 245, 247) : Color.FromRgb(40, 56, 50)),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            btnClose.Content = xCan;
            ControlTemplate ct = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(14));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            ct.VisualTree = bd;
            btnClose.Template = ct;
            btnClose.MouseEnter += delegate
            {
                btnClose.Background = new SolidColorBrush(Color.FromRgb(255, 95, 87));
                btnClose.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 135, 128));
            };
            btnClose.MouseLeave += delegate
            {
                btnClose.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
                btnClose.BorderBrush = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
            };
            btnClose.Click += delegate { dlg.Close(); };
            hdrGrid.Children.Add(btnClose);
            hdr.Child = hdrGrid;

            FunnelWindowAnimator.AttachNativeDrag(dlg, hdr, null);

            StackPanel body = new StackPanel { Margin = new Thickness(18, 14, 18, 16) };
            dock.Children.Add(hdr);
            dock.Children.Add(body);
            root.Child = dock;
            dlg.Content = root;
            dlg.Tag = body;
            return dlg;
        }

        private static TextBlock MakeLabel(string text, bool isDark)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(156, 179, 171) : Color.FromRgb(71, 94, 86)),
                Margin = new Thickness(0, 0, 0, 6)
            };
        }

        private static TextBox MakeTextBox(string text, bool isDark)
        {
            return new TextBox
            {
                Text = text,
                Height = 36,
                Padding = new Thickness(10, 6, 10, 6),
                FontSize = 13.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(isDark ? Color.FromRgb(11, 17, 16) : Color.FromRgb(242, 246, 244)),
                Foreground = new SolidColorBrush(isDark ? Color.FromRgb(242, 247, 245) : Color.FromRgb(17, 26, 23)),
                CaretBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(42, 255, 255, 255) : Color.FromArgb(40, 17, 26, 23)),
                BorderThickness = new Thickness(1)
            };
        }

        private static Button MakeDialogBtn(string text, bool primary, bool isDark)
        {
            Button b = new Button
            {
                Content = text,
                Height = 36,
                MinWidth = 96,
                Padding = new Thickness(16, 0, 16, 0),
                FontSize = 13,
                FontWeight = primary ? FontWeights.Bold : FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(primary ? Color.FromRgb(4, 34, 22) : (isDark ? Color.FromRgb(242, 247, 245) : Color.FromRgb(17, 26, 23))),
                Background = primary
                    ? (Brush)new LinearGradientBrush(Color.FromRgb(32, 201, 144), Color.FromRgb(16, 185, 129), 90)
                    : new SolidColorBrush(isDark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(18, 17, 26, 23)),
                BorderBrush = new SolidColorBrush(primary ? Color.FromArgb(110, 52, 211, 153) : Color.FromArgb(45, 255, 255, 255)),
                BorderThickness = new Thickness(1)
            };
            ControlTemplate ct = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            cp.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 14, 0));
            bd.AppendChild(cp);
            ct.VisualTree = bd;
            b.Template = ct;
            return b;
        }
    }
}
