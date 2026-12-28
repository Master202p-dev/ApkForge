using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using Microsoft.Win32;

namespace ApkForge
{
    public sealed class MainWindow : Window
    {
        private readonly ProjectManager _pm;
        private readonly PreviewServer _previewServer = new PreviewServer();
        private AppSettings _settings;
        private List<ProjectData> _projects = new List<ProjectData>();
        private ProjectData _current;
        private string _activeWwwFile = "index.html";
        private string _activeTab = "code"; // code | config | build | preview | settings
        private bool _isBuilding;
        private bool _isMaximizedCustom;
        private Rect _restoreBounds;
        private bool _previewLandscape;
        private FunnelWindowAnimator _funnel;
        private bool _suppressUiEvents;

        // Core containers
        private Border _rootBorder;
        private Border _titleBar;
        private TextBlock _hdrActivePill;
        private TextBox _tbSearch;
        private TextBlock _lblSearchPlaceholder;
        private StackPanel _projectListPanel;
        private TextBlock _lblProjectsCount;
        private TextBlock _lblUnlimited;
        private Button _btnNewProject, _btnImportZipPrj, _btnSettingsNav;
        private Button _tabCode, _tabConfig, _tabBuild, _tabPreview;
        private Grid _viewCode, _viewConfig, _viewBuild, _viewPreview, _viewSettings;
        private Border _toastBorder;
        private TextBlock _toastText;

        // Code tab controls
        private Button _btnModeLocal, _btnModeUrl;
        private StackPanel _urlPanel;
        private TextBox _tbStartUrl;
        private ListBox _lbFiles;
        private TextBox _tbCode;
        private TextBlock _lblEditorStats;
        private Button _btnAddFile, _btnImpFile, _btnImpFolder, _btnImpZip, _btnDelFile, _btnSaveCode;

        // Config tab controls
        private Image _imgConfigIcon;
        private TextBox _tbAppName, _tbPkgId, _tbIconSymbol, _tbIconColor, _tbStatusColor, _tbNavColor, _tbSplashColor;
        private ComboBox _cbOrient;
        private CheckBox _chkFull, _chkSplash, _chkKeep, _chkZoom, _chkBack;
        private CheckBox _chkPermNet, _chkPermCam, _chkPermMic, _chkPermLoc, _chkPermVib;
        private TextBlock _lblCertFp;
        private Button _btnUploadIcon, _btnGenIcon, _btnSaveConfig, _btnAutoPkg;

        // Build tab controls
        private TextBox _tbVerName, _tbVerCode;
        private TextBlock _lblVerHeroBadge, _lblBuildStatus;
        private Button _btnBumpMinor, _btnBumpMajor, _btnBuildApk, _btnBumpAndBuild;
        private ProgressBar _buildProgress;
        private TextBox _tbBuildLog;
        private StackPanel _buildHistoryPanel;

        // Preview tab controls
        private Border _phoneFrame;
        private Border _phoneStatusBar;
        private TextBlock _phoneStatusTitle;
        private WebBrowser _previewBrowser;
        private Button _btnPrevRefresh, _btnPrevRotate, _btnPrevBrowser;

        // Settings tab controls
        private Button _btnLangRu, _btnLangEn, _btnThemeDark, _btnThemeLight;
        private Button _btnOpenProjectsDir, _btnExportZip, _btnDupPrj, _btnDelPrj, _btnCheckUpdates, _btnTelemetryPreview;
        private CheckBox _chkTelemetryOptIn;
        private TextBlock _lblUpdateInfo;

        public MainWindow(ProjectManager pm, string startLangOverride, string startThemeOverride, string startTabOverride)
        {
            _pm = pm;
            _settings = _pm.LoadSettings();
            if (!string.IsNullOrEmpty(startLangOverride)) _settings.lang = startLangOverride;
            if (!string.IsNullOrEmpty(startThemeOverride)) _settings.theme = startThemeOverride;
            if (!string.IsNullOrEmpty(startTabOverride)) _activeTab = startTabOverride;
            Lang.Current = _settings.lang;

            Win32Helper.EnableModernWebBrowserEmulation();

            Title = "ApkForge";
            Width = 1220;
            Height = 780;
            MinWidth = 960;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            Opacity = 0;

            LoadAppIcon();
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(6),
                CornerRadius = new CornerRadius(14),
                GlassFrameThickness = new Thickness(0)
            });

            LoadResourcesAndTemplates();
            ApplyThemeBrushes(_settings.theme != "light");
            BuildVisualTree();

            SystemParameters.StaticPropertyChanged += delegate
            {
                Dispatcher.BeginInvoke(new Action(delegate { FunnelWindowAnimator.ApplyMotionResources(Resources); }));
            };

            SourceInitialized += delegate { Win32Helper.ApplyRoundedCorners(this); };
            Loaded += delegate
            {
                _funnel = new FunnelWindowAnimator(this, _rootBorder);
                _funnel.PlayOpen(380);
                RefreshProjects(_settings.lastProjectId);
                SwitchTab(_activeTab);
            };
            Closing += delegate
            {
                SaveActiveCodeSilent();
                _previewServer.Dispose();
            };
        }

        private void LoadAppIcon()
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon.ico"))
                {
                    if (s != null) Icon = BitmapFrame.Create(s);
                }
            }
            catch { }
        }

        private void LoadResourcesAndTemplates()
        {
            bool anim = !FunnelWindowAnimator.ReduceMotion;
            string dPress  = anim ? "0:0:0.075" : "0:0:0.001";
            string dHover  = anim ? "0:0:0.160" : "0:0:0.001";
            string dExit   = anim ? "0:0:0.220" : "0:0:0.001";
            string dSpring = anim ? "0:0:0.280" : "0:0:0.001";
            string dBtnSpr = anim ? "0:0:0.320" : "0:0:0.001";

            string xaml = (@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Duration x:Key='DurPress'>__DPRESS__</Duration>
  <Duration x:Key='DurHover'>__DHOVER__</Duration>
  <Duration x:Key='DurExit'>__DEXIT__</Duration>
  <Duration x:Key='DurSpring'>__DSPRING__</Duration>
  <Duration x:Key='DurBtnSpr'>__DBTNSPR__</Duration>
  <CubicEase x:Key='EaseOut' EasingMode='EaseOut'/>
  <BackEase  x:Key='Spring'  EasingMode='EaseOut' Amplitude='0.45'/>

  <LinearGradientBrush x:Key='GlassBorderSpecular' StartPoint='0,0' EndPoint='0,1'>
    <GradientStop Color='#38FFFFFF' Offset='0'/>
    <GradientStop Color='#14FFFFFF' Offset='1'/>
  </LinearGradientBrush>

  <Style x:Key='GlassCircle' TargetType='Button'>
    <Setter Property='Width' Value='28'/><Setter Property='Height' Value='28'/>
    <Setter Property='Margin' Value='6,0,0,0'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Focusable' Value='False'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='Foreground' Value='{DynamicResource WinBtnFg}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid RenderTransformOrigin='0.5,0.5' Background='Transparent' SnapsToDevicePixels='True'>
        <Grid.RenderTransform><ScaleTransform x:Name='sc' ScaleX='1' ScaleY='1'/></Grid.RenderTransform>
        <Border CornerRadius='14' Background='{DynamicResource WinBtnIdleBg}' BorderBrush='{StaticResource GlassBorderSpecular}' BorderThickness='1'/>
        <Border x:Name='hoverBg' CornerRadius='14' Background='{TemplateBinding Background}'
                BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Opacity='0' IsHitTestVisible='False'/>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hoverBg' Storyboard.TargetProperty='Opacity' To='1'
                             Duration='{StaticResource DurHover}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hoverBg' Storyboard.TargetProperty='Opacity' To='0'
                             Duration='{StaticResource DurExit}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsPressed' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.88' Duration='{StaticResource DurPress}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.88' Duration='{StaticResource DurPress}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1'
                             Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1'
                             Duration='{StaticResource DurSpring}' EasingFunction='{StaticResource Spring}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
    <Style.Triggers>
      <DataTrigger Binding='{Binding IsActive, RelativeSource={RelativeSource AncestorType=Window}}' Value='False'>
        <Setter Property='Opacity' Value='0.45'/>
      </DataTrigger>
    </Style.Triggers>
  </Style>

  <Style x:Key='AliveBtn' TargetType='Button'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='FontWeight' Value='SemiBold'/>
    <Setter Property='Height' Value='36'/>
    <Setter Property='Padding' Value='14,0'/>
    <Setter Property='Foreground' Value='{DynamicResource TextBrush}'/>
    <Setter Property='Background' Value='{DynamicResource GlassBtnBg}'/>
    <Setter Property='BorderBrush' Value='{StaticResource GlassBorderSpecular}'/>
    <Setter Property='BorderThickness' Value='1'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid RenderTransformOrigin='0.5,0.5' SnapsToDevicePixels='True'>
        <Grid.RenderTransform>
          <TransformGroup>
            <ScaleTransform x:Name='sc' ScaleX='1' ScaleY='1'/>
            <TranslateTransform x:Name='tr' Y='0'/>
          </TransformGroup>
        </Grid.RenderTransform>
        <Border x:Name='bd' CornerRadius='10' Background='{TemplateBinding Background}'
                BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}'>
          <Grid ClipToBounds='True'>
            <Border x:Name='hv' CornerRadius='9' Background='#22FFFFFF' Opacity='0' IsHitTestVisible='False'/>
            <Border x:Name='spot' CornerRadius='9' Opacity='0' IsHitTestVisible='False'/>
            <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Grid>
        </Border>
        <Border x:Name='focusRing' CornerRadius='11' Margin='-2' BorderBrush='#10B981' BorderThickness='2' Opacity='0' IsHitTestVisible='False'/>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hv' Storyboard.TargetProperty='Opacity' To='1' Duration='{StaticResource DurHover}' EasingFunction='{StaticResource EaseOut}'/>
            <DoubleAnimation Storyboard.TargetName='tr' Storyboard.TargetProperty='Y' To='-1' Duration='{StaticResource DurHover}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='hv' Storyboard.TargetProperty='Opacity' To='0' Duration='{StaticResource DurExit}' EasingFunction='{StaticResource EaseOut}'/>
            <DoubleAnimation Storyboard.TargetName='tr' Storyboard.TargetProperty='Y' To='0' Duration='{StaticResource DurExit}' EasingFunction='{StaticResource EaseOut}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsPressed' Value='True'>
          <Trigger.EnterActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='0.955' Duration='{StaticResource DurPress}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='0.955' Duration='{StaticResource DurPress}'/>
          </Storyboard></BeginStoryboard></Trigger.EnterActions>
          <Trigger.ExitActions><BeginStoryboard><Storyboard>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleX' To='1' Duration='{StaticResource DurBtnSpr}' EasingFunction='{StaticResource Spring}'/>
            <DoubleAnimation Storyboard.TargetName='sc' Storyboard.TargetProperty='ScaleY' To='1' Duration='{StaticResource DurBtnSpr}' EasingFunction='{StaticResource Spring}'/>
          </Storyboard></BeginStoryboard></Trigger.ExitActions>
        </Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'>
          <Setter TargetName='focusRing' Property='Opacity' Value='0.85'/>
        </Trigger>
        <Trigger Property='IsEnabled' Value='False'>
          <Setter Property='Opacity' Value='0.40'/>
        </Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>

  <Style x:Key='PrimaryBtn' TargetType='Button' BasedOn='{StaticResource AliveBtn}'>
    <Setter Property='Height' Value='40'/>
    <Setter Property='FontWeight' Value='Bold'/>
    <Setter Property='Foreground' Value='#042216'/>
    <Setter Property='BorderBrush' Value='#6634D399'/>
    <Setter Property='Background'>
      <Setter.Value>
        <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
          <GradientStop Color='#26CF96' Offset='0'/>
          <GradientStop Color='#10B981' Offset='1'/>
        </LinearGradientBrush>
      </Setter.Value>
    </Setter>
  </Style>

  <Style x:Key='DangerBtn' TargetType='Button' BasedOn='{StaticResource AliveBtn}'>
    <Setter Property='Foreground' Value='#F87171'/>
    <Setter Property='Background' Value='#24F87171'/>
    <Setter Property='BorderBrush' Value='#4CF87171'/>
  </Style>
</ResourceDictionary>")
                .Replace("__DPRESS__", dPress)
                .Replace("__DHOVER__", dHover)
                .Replace("__DEXIT__", dExit)
                .Replace("__DSPRING__", dSpring)
                .Replace("__DBTNSPR__", dBtnSpr);

            ResourceDictionary rd = (ResourceDictionary)XamlReader.Parse(xaml);
            foreach (object key in rd.Keys) Resources[key] = rd[key];
            FunnelWindowAnimator.ApplyMotionResources(Resources);
        }

        private void ApplyThemeBrushes(bool dark)
        {
            Resources["BgBrush"]        = new SolidColorBrush(dark ? Color.FromRgb(11, 17, 16) : Color.FromRgb(242, 246, 244));
            Resources["SidebarBrush"]   = new SolidColorBrush(dark ? Color.FromRgb(14, 21, 20) : Color.FromRgb(233, 240, 236));
            Resources["SurfaceBrush"]   = new SolidColorBrush(dark ? Color.FromRgb(18, 27, 25) : Color.FromRgb(255, 255, 255));
            Resources["SurfaceAltBrush"]= new SolidColorBrush(dark ? Color.FromRgb(23, 35, 32) : Color.FromRgb(238, 244, 241));
            Resources["CodeBgBrush"]    = new SolidColorBrush(dark ? Color.FromRgb(9, 14, 13)  : Color.FromRgb(247, 250, 248));
            Resources["BorderBrush"]    = new SolidColorBrush(dark ? Color.FromArgb(26, 255, 255, 255) : Color.FromArgb(26, 17, 26, 23));
            Resources["TextBrush"]      = new SolidColorBrush(dark ? Color.FromRgb(242, 247, 245) : Color.FromRgb(17, 26, 23));
            Resources["MutedBrush"]     = new SolidColorBrush(dark ? Color.FromRgb(156, 179, 171) : Color.FromRgb(71, 94, 86));
            Resources["AccentTextBrush"]= new SolidColorBrush(dark ? Color.FromRgb(52, 211, 153) : Color.FromRgb(4, 120, 87));
            Resources["GlassBtnBg"]     = new SolidColorBrush(dark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(14, 17, 26, 23));
            Resources["WinBtnIdleBg"]   = new SolidColorBrush(dark ? Color.FromArgb(20, 255, 255, 255) : Color.FromArgb(14, 17, 26, 23));
            Resources["WinBtnFg"]       = new SolidColorBrush(dark ? Color.FromRgb(214, 245, 247) : Color.FromRgb(30, 44, 40));
        }

        private void BuildVisualTree()
        {
            _rootBorder = new Border
            {
                CornerRadius = new CornerRadius(14),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true
            };
            _rootBorder.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            _rootBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

            Grid outer = new Grid();
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            outer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // --- TOP TITLEBAR (NO RU|EN switcher here per rule 9!) ---
            _titleBar = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Background = Brushes.Transparent,
                Padding = new Thickness(14, 0, 12, 0)
            };
            _titleBar.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(272) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Brand + active project badge
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border logoBox = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(7),
                Background = new LinearGradientBrush(Color.FromRgb(52, 211, 153), Color.FromRgb(5, 150, 105), 45),
                Margin = new Thickness(0, 0, 9, 0)
            };
            logoBox.Child = new TextBlock
            {
                Text = "</>",
                FontSize = 10.5,
                FontWeight = FontWeights.ExtraBold,
                Foreground = new SolidColorBrush(Color.FromRgb(4, 34, 22)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            brandRow.Children.Add(logoBox);
            TextBlock brandTitle = new TextBlock
            {
                Text = "ApkForge",
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            brandTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            brandRow.Children.Add(brandTitle);

            Border pillBd = new Border
            {
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(9, 2, 9, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(30, 16, 185, 129)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(72, 52, 211, 153)),
                BorderThickness = new Thickness(1)
            };
            _hdrActivePill = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis };
            _hdrActivePill.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            Typography.SetNumeralAlignment(_hdrActivePill, FontNumeralAlignment.Tabular);
            pillBd.Child = _hdrActivePill;
            brandRow.Children.Add(pillBd);
            Grid.SetColumn(brandRow, 0);
            hdr.Children.Add(brandRow);

            // Centered Workspace Tabs
            StackPanel tabRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _tabCode = MakeHeaderTab("code");
            _tabConfig = MakeHeaderTab("config");
            _tabBuild = MakeHeaderTab("build");
            _tabPreview = MakeHeaderTab("preview");
            tabRow.Children.Add(_tabCode);
            tabRow.Children.Add(_tabConfig);
            tabRow.Children.Add(_tabBuild);
            tabRow.Children.Add(_tabPreview);
            Grid.SetColumn(tabRow, 1);
            hdr.Children.Add(tabRow);

            // Right-aligned Glass Circles (28x28 px: -, max, x)
            StackPanel winBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            winBtns.Children.Add(MakeGlassCircle(Color.FromRgb(254, 188, 46), Color.FromRgb(255, 213, 110), Color.FromRgb(61, 40, 0), "M 2.5,6 L 9.5,6", delegate { _funnel.AnimateMinimize(380); }));
            winBtns.Children.Add(MakeGlassCircle(Color.FromRgb(40, 200, 64), Color.FromRgb(92, 228, 112), Color.FromRgb(5, 51, 13), "M 2.6,6.6 L 2.6,9.4 L 5.4,9.4 M 6.6,2.6 L 9.4,2.6 L 9.4,5.4", delegate { ToggleMaximize(); }));
            winBtns.Children.Add(MakeGlassCircle(Color.FromRgb(255, 95, 87), Color.FromRgb(255, 135, 128), Colors.White, "M 3.2,3.2 L 8.8,8.8 M 8.8,3.2 L 3.2,8.8", delegate { _funnel.AnimateClose(); }));
            Grid.SetColumn(winBtns, 2);
            hdr.Children.Add(winBtns);

            _titleBar.Child = hdr;
            FunnelWindowAnimator.AttachNativeDrag(this, _titleBar, ToggleMaximize);
            Grid.SetRow(_titleBar, 0);
            outer.Children.Add(_titleBar);

            // --- MAIN BODY: LEFT SIDEBAR + RIGHT WORKSPACE ---
            Grid body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(276) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border sidebar = BuildSidebar();
            Grid.SetColumn(sidebar, 0);
            body.Children.Add(sidebar);

            Grid rightArea = new Grid { Margin = new Thickness(18, 14, 18, 14) };
            _viewCode = BuildCodeView();
            _viewConfig = BuildConfigView();
            _viewBuild = BuildBuildView();
            _viewPreview = BuildPreviewView();
            _viewSettings = BuildSettingsView();

            rightArea.Children.Add(_viewCode);
            rightArea.Children.Add(_viewConfig);
            rightArea.Children.Add(_viewBuild);
            rightArea.Children.Add(_viewPreview);
            rightArea.Children.Add(_viewSettings);

            // Floating Toast notification
            _toastBorder = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(14, 9, 14, 9),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromRgb(18, 40, 34)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(120, 52, 211, 153)),
                BorderThickness = new Thickness(1),
                Opacity = 0,
                IsHitTestVisible = false
            };
            _toastText = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(Color.FromRgb(242, 247, 245)) };
            _toastBorder.Child = _toastText;
            rightArea.Children.Add(_toastBorder);

            Grid.SetColumn(rightArea, 1);
            body.Children.Add(rightArea);

            Grid.SetRow(body, 1);
            outer.Children.Add(body);
            _rootBorder.Child = outer;
            Content = _rootBorder;

            ApplyLocalizedTexts();
        }

        private Button MakeGlassCircle(Color hoverBg, Color hoverBd, Color hoverFg, string pathData, Action onClick)
        {
            Button b = new Button
            {
                Style = (Style)Resources["GlassCircle"],
                Background = new SolidColorBrush(hoverBg),
                BorderBrush = new SolidColorBrush(hoverBd)
            };
            Canvas c = new Canvas { Width = 12, Height = 12 };
            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            p.SetResourceReference(Shape.StrokeProperty, "WinBtnFg");
            c.Children.Add(p);
            b.Content = c;
            b.MouseEnter += delegate { p.Stroke = new SolidColorBrush(hoverFg); };
            b.MouseLeave += delegate { p.SetResourceReference(Shape.StrokeProperty, "WinBtnFg"); };
            b.Click += delegate { onClick(); };
            return b;
        }

        private Button MakeHeaderTab(string tabKey)
        {
            Button b = new Button
            {
                Style = (Style)Resources["AliveBtn"],
                Height = 32,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(3, 0, 3, 0),
                FontSize = 12.8,
                Tag = tabKey
            };
            b.Click += delegate { SwitchTab(tabKey); };
            return b;
        }

        private Border BuildSidebar()
        {
            Border sb = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, 12, 12, 12) };
            sb.SetResourceReference(Border.BackgroundProperty, "SidebarBrush");
            sb.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

            DockPanel dock = new DockPanel();

            // Top controls: New Project + Import + Search
            StackPanel top = new StackPanel();
            DockPanel.SetDock(top, Dock.Top);

            Grid actRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            actRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _btnNewProject = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 38 };
            AttachSpotlightOnLoad(_btnNewProject);
            _btnNewProject.Click += delegate { CreateNewProjectFlow(); };
            Grid.SetColumn(_btnNewProject, 0);
            actRow.Children.Add(_btnNewProject);

            _btnImportZipPrj = new Button { Style = (Style)Resources["AliveBtn"], Height = 38, Padding = new Thickness(11, 0, 11, 0) };
            _btnImportZipPrj.Click += delegate { ImportProjectZipFlow(); };
            Grid.SetColumn(_btnImportZipPrj, 2);
            actRow.Children.Add(_btnImportZipPrj);
            top.Children.Add(actRow);

            Grid searchWrap = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            _tbSearch = MakeInputBox("");
            _tbSearch.Height = 34;
            _lblSearchPlaceholder = new TextBlock
            {
                Text = Lang.T("SearchProjects"),
                FontSize = 12.5,
                Margin = new Thickness(11, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Opacity = 0.65
            };
            _lblSearchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            _tbSearch.TextChanged += delegate
            {
                _lblSearchPlaceholder.Visibility = string.IsNullOrEmpty(_tbSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
                RenderProjectList();
            };
            searchWrap.Children.Add(_tbSearch);
            searchWrap.Children.Add(_lblSearchPlaceholder);
            top.Children.Add(searchWrap);

            _lblProjectsCount = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 8) };
            _lblProjectsCount.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Typography.SetNumeralAlignment(_lblProjectsCount, FontNumeralAlignment.Tabular);
            top.Children.Add(_lblProjectsCount);
            dock.Children.Add(top);

            // Bottom Footer: Unlimited badge + Settings button + Version
            Border foot = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 10, 0, 0), Margin = new Thickness(0, 8, 0, 0) };
            foot.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            DockPanel.SetDock(foot, Dock.Bottom);

            StackPanel footCol = new StackPanel();
            Grid fRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            _lblUnlimited = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _lblUnlimited.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            fRow.Children.Add(_lblUnlimited);
            TextBlock verTag = new TextBlock { Text = "v" + VersionInfo.Current, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            verTag.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Typography.SetNumeralAlignment(verTag, FontNumeralAlignment.Tabular);
            fRow.Children.Add(verTag);
            footCol.Children.Add(fRow);

            _btnSettingsNav = new Button { Style = (Style)Resources["AliveBtn"], Height = 36, HorizontalAlignment = HorizontalAlignment.Stretch };
            _btnSettingsNav.Click += delegate { SwitchTab("settings"); };
            footCol.Children.Add(_btnSettingsNav);
            foot.Child = footCol;
            dock.Children.Add(foot);

            // Scrollable Project Cards
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _projectListPanel = new StackPanel();
            sv.Content = _projectListPanel;
            dock.Children.Add(sv);

            sb.Child = dock;
            return sb;
        }

        // --- TAB 1: CODE & FILES ---
        private Grid BuildCodeView()
        {
            Grid g = new Grid();
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top source mode card
            Border modeCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel mc = new StackPanel();
            StackPanel mRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnModeLocal = new Button { Style = (Style)Resources["AliveBtn"], Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            _btnModeUrl = new Button { Style = (Style)Resources["AliveBtn"], Height = 32 };
            _btnModeLocal.Click += delegate { SetSourceMode("local"); };
            _btnModeUrl.Click += delegate { SetSourceMode("url"); };
            mRow.Children.Add(_btnModeLocal);
            mRow.Children.Add(_btnModeUrl);
            mc.Children.Add(mRow);

            _urlPanel = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Visibility = Visibility.Collapsed };
            _urlPanel.Children.Add(MakeMutedLabel("StartUrlLabel"));
            _tbStartUrl = MakeInputBox("https://example.com");
            _tbStartUrl.LostFocus += delegate { if (_current != null) { _current.startUrl = _tbStartUrl.Text.Trim(); _pm.SaveProject(_current); } };
            _urlPanel.Children.Add(_tbStartUrl);
            mc.Children.Add(_urlPanel);
            modeCard.Child = mc;
            Grid.SetRow(modeCard, 0);
            g.Children.Add(modeCard);

            // Main split: File Explorer (220px) + Code Editor (*)
            Grid split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(225) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border fileCard = MakeCard(new Thickness(0));
            DockPanel fDock = new DockPanel();
            TextBlock fHdr = MakeSectionHeader("ProjectFiles");
            DockPanel.SetDock(fHdr, Dock.Top);
            fDock.Children.Add(fHdr);

            WrapPanel fBtns = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(fBtns, Dock.Bottom);
            _btnAddFile = MakeSmallBtn(delegate { AddWwwFileFlow(); });
            _btnImpFile = MakeSmallBtn(delegate { ImportSingleFileFlow(); });
            _btnImpFolder = MakeSmallBtn(delegate { ImportFolderFlow(); });
            _btnImpZip = MakeSmallBtn(delegate { ImportWwwZipFlow(); });
            _btnDelFile = MakeSmallBtn(delegate { DeleteActiveFileFlow(); });
            _btnDelFile.Style = (Style)Resources["DangerBtn"];
            _btnDelFile.Height = 30;
            _btnDelFile.Padding = new Thickness(10, 0, 10, 0);
            _btnDelFile.Margin = new Thickness(0, 4, 4, 0);
            fBtns.Children.Add(_btnAddFile);
            fBtns.Children.Add(_btnImpFile);
            fBtns.Children.Add(_btnImpFolder);
            fBtns.Children.Add(_btnImpZip);
            fBtns.Children.Add(_btnDelFile);
            fDock.Children.Add(fBtns);

            _lbFiles = new ListBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 13
            };
            _lbFiles.SetResourceReference(ListBox.ForegroundProperty, "TextBrush");
            _lbFiles.ItemContainerStyle = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
       TargetType='ListBoxItem'>
  <Setter Property='Padding' Value='10,7'/>
  <Setter Property='Margin' Value='0,0,0,4'/>
  <Setter Property='Cursor' Value='Hand'/>
  <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='ListBoxItem'>
        <Border x:Name='b' CornerRadius='8' Padding='{TemplateBinding Padding}' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'>
          <ContentPresenter/>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property='IsMouseOver' Value='True'>
            <Setter TargetName='b' Property='Background' Value='#14FFFFFF'/>
          </Trigger>
          <Trigger Property='IsSelected' Value='True'>
            <Setter TargetName='b' Property='Background' Value='#2610B981'/>
            <Setter TargetName='b' Property='BorderBrush' Value='#7034D399'/>
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");
            _lbFiles.SelectionChanged += delegate
            {
                if (_suppressUiEvents || _lbFiles.SelectedItem == null) return;
                SaveActiveCodeSilent();
                _activeWwwFile = _lbFiles.SelectedItem.ToString();
                LoadActiveFileContent();
            };
            fDock.Children.Add(_lbFiles);
            fileCard.Child = fDock;
            Grid.SetColumn(fileCard, 0);
            split.Children.Add(fileCard);

            // Code Editor Card
            Border edCard = MakeCard(new Thickness(0));
            DockPanel edDock = new DockPanel();

            DockPanel edTop = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(edTop, Dock.Top);
            _lblEditorStats = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            _lblEditorStats.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            Typography.SetNumeralAlignment(_lblEditorStats, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(_lblEditorStats, Dock.Left);
            edTop.Children.Add(_lblEditorStats);

            StackPanel edActions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            AddSnippetBtn(edActions, "Toast", "ApkForge.showToast('Привет!');");
            AddSnippetBtn(edActions, "Vibrate", "ApkForge.vibrate(30);");
            AddSnippetBtn(edActions, "Share", "ApkForge.shareText('Share', 'Made with ApkForge');");
            _btnSaveCode = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 30, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(6, 0, 0, 0) };
            _btnSaveCode.Click += delegate { SaveActiveCodeSilent(); ShowToast(Lang.T("Saved")); };
            edActions.Children.Add(_btnSaveCode);
            edTop.Children.Add(edActions);
            edDock.Children.Add(edTop);

            _tbCode = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New"),
                FontSize = 13.2,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(12),
                BorderThickness = new Thickness(1)
            };
            _tbCode.SetResourceReference(TextBox.BackgroundProperty, "CodeBgBrush");
            _tbCode.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
            _tbCode.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            _tbCode.CaretBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
            _tbCode.TextChanged += delegate { UpdateEditorStats(); };
            edDock.Children.Add(_tbCode);
            edCard.Child = edDock;
            Grid.SetColumn(edCard, 2);
            split.Children.Add(edCard);

            Grid.SetRow(split, 1);
            g.Children.Add(split);
            return g;
        }

        private void AddSnippetBtn(StackPanel parent, string label, string snippet)
        {
            Button b = new Button
            {
                Style = (Style)Resources["AliveBtn"],
                Height = 28,
                FontSize = 11.5,
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(4, 0, 0, 0),
                Content = "+ " + label
            };
            b.Click += delegate
            {
                int idx = _tbCode.CaretIndex;
                _tbCode.Text = _tbCode.Text.Insert(idx, snippet);
                _tbCode.CaretIndex = idx + snippet.Length;
                _tbCode.Focus();
            };
            parent.Children.Add(b);
        }

        // --- TAB 2: APK CONFIG & ICON STUDIO ---
        private Grid BuildConfigView()
        {
            Grid g = new Grid { Visibility = Visibility.Collapsed };
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel sp = new StackPanel { Margin = new Thickness(0, 0, 6, 16) };

            // Row 1: Identity + Icon Studio side by side
            Grid topGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Identity Card
            Border idCard = MakeCard(new Thickness(0));
            StackPanel idCol = new StackPanel();
            idCol.Children.Add(MakeSectionHeader("AppIdentity"));
            idCol.Children.Add(MakeMutedLabel("AppName"));
            _tbAppName = MakeInputBox("");
            _tbAppName.Margin = new Thickness(0, 0, 0, 10);
            idCol.Children.Add(_tbAppName);

            idCol.Children.Add(MakeMutedLabel("PackageId"));
            Grid pkgRow = new Grid();
            pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            pkgRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _tbPkgId = MakeInputBox("");
            Grid.SetColumn(_tbPkgId, 0);
            pkgRow.Children.Add(_tbPkgId);
            _btnAutoPkg = new Button { Style = (Style)Resources["AliveBtn"], Height = 34, Padding = new Thickness(12, 0, 12, 0) };
            _btnAutoPkg.Click += delegate
            {
                _tbPkgId.Text = "com.apkforge." + ProjectManager.Slugify(_tbAppName.Text);
            };
            Grid.SetColumn(_btnAutoPkg, 2);
            pkgRow.Children.Add(_btnAutoPkg);
            idCol.Children.Add(pkgRow);
            idCard.Child = idCol;
            Grid.SetColumn(idCard, 0);
            topGrid.Children.Add(idCard);

            // Icon Studio Card
            Border icCard = MakeCard(new Thickness(0));
            StackPanel icCol = new StackPanel();
            icCol.Children.Add(MakeSectionHeader("IconStudio"));
            DockPanel icBody = new DockPanel();
            Border icPreviewWrap = new Border
            {
                Width = 82,
                Height = 82,
                CornerRadius = new CornerRadius(18),
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 14, 0),
                BorderThickness = new Thickness(1)
            };
            icPreviewWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            _imgConfigIcon = new Image { Stretch = Stretch.UniformToFill };
            icPreviewWrap.Child = _imgConfigIcon;
            DockPanel.SetDock(icPreviewWrap, Dock.Left);
            icBody.Children.Add(icPreviewWrap);

            StackPanel icCtrls = new StackPanel();
            Grid icTopBtns = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            icTopBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            icTopBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            icTopBtns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _btnUploadIcon = new Button { Style = (Style)Resources["AliveBtn"], Height = 32 };
            _btnUploadIcon.Click += delegate { UploadIconFlow(); };
            Grid.SetColumn(_btnUploadIcon, 0);
            icTopBtns.Children.Add(_btnUploadIcon);

            _btnGenIcon = new Button { Style = (Style)Resources["AliveBtn"], Height = 32 };
            _btnGenIcon.Click += delegate
            {
                if (_current == null) return;
                _pm.GenerateBadgeIcon(_current.id, _tbIconSymbol.Text, _tbIconColor.Text);
                RefreshIconPreview();
                RenderProjectList();
                ShowToast(Lang.T("Saved"));
            };
            Grid.SetColumn(_btnGenIcon, 2);
            icTopBtns.Children.Add(_btnGenIcon);
            icCtrls.Children.Add(icTopBtns);

            Grid icInputs = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            icInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            icInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            icInputs.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _tbIconSymbol = MakeInputBox("A");
            _tbIconSymbol.MaxLength = 2;
            _tbIconSymbol.TextAlignment = TextAlignment.Center;
            Grid.SetColumn(_tbIconSymbol, 0);
            icInputs.Children.Add(_tbIconSymbol);
            _tbIconColor = MakeInputBox("#10B981");
            Grid.SetColumn(_tbIconColor, 2);
            icInputs.Children.Add(_tbIconColor);
            icCtrls.Children.Add(icInputs);

            // Color quick swatches
            StackPanel swatches = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (string hex in new string[] { "#10B981", "#0EA5E9", "#6366F1", "#F59E0B", "#EF4444", "#EC4899" })
            {
                string h = hex;
                Button sw = new Button
                {
                    Width = 22, Height = 22, Margin = new Thickness(0, 0, 6, 0), Cursor = Cursors.Hand,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)),
                    BorderThickness = new Thickness(0)
                };
                ControlTemplate st = new ControlTemplate(typeof(Button));
                FrameworkElementFactory sbd = new FrameworkElementFactory(typeof(Border));
                sbd.SetValue(Border.CornerRadiusProperty, new CornerRadius(11));
                sbd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
                st.VisualTree = sbd;
                sw.Template = st;
                sw.Click += delegate { _tbIconColor.Text = h; _btnGenIcon.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
                swatches.Children.Add(sw);
            }
            icCtrls.Children.Add(swatches);
            icBody.Children.Add(icCtrls);
            icCol.Children.Add(icBody);
            icCard.Child = icCol;
            Grid.SetColumn(icCard, 2);
            topGrid.Children.Add(icCard);
            sp.Children.Add(topGrid);

            // Row 2: Appearance + Permissions side by side
            Grid midGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border appCard = MakeCard(new Thickness(0));
            StackPanel appCol = new StackPanel();
            appCol.Children.Add(MakeSectionHeader("Appearance"));
            appCol.Children.Add(MakeMutedLabel("Orientation"));
            _cbOrient = new ComboBox { Height = 34, Margin = new Thickness(0, 0, 0, 10), VerticalContentAlignment = VerticalAlignment.Center };
            appCol.Children.Add(_cbOrient);

            Grid colorGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            colorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel c1 = new StackPanel(); c1.Children.Add(MakeMutedLabel("StatusBarColor")); _tbStatusColor = MakeInputBox("#0B1110"); c1.Children.Add(_tbStatusColor);
            StackPanel c2 = new StackPanel(); c2.Children.Add(MakeMutedLabel("NavBarColor")); _tbNavColor = MakeInputBox("#0B1110"); c2.Children.Add(_tbNavColor);
            StackPanel c3 = new StackPanel(); c3.Children.Add(MakeMutedLabel("SplashColor")); _tbSplashColor = MakeInputBox("#0B1110"); c3.Children.Add(_tbSplashColor);
            Grid.SetColumn(c1, 0); Grid.SetColumn(c2, 2); Grid.SetColumn(c3, 4);
            colorGrid.Children.Add(c1); colorGrid.Children.Add(c2); colorGrid.Children.Add(c3);
            appCol.Children.Add(colorGrid);

            _chkFull = MakeCheckBox("ChkFullscreen");
            _chkSplash = MakeCheckBox("ChkSplash");
            _chkKeep = MakeCheckBox("ChkKeepScreen");
            _chkZoom = MakeCheckBox("ChkZoom");
            _chkBack = MakeCheckBox("ChkBackHistory");
            appCol.Children.Add(_chkFull);
            appCol.Children.Add(_chkSplash);
            appCol.Children.Add(_chkKeep);
            appCol.Children.Add(_chkZoom);
            appCol.Children.Add(_chkBack);
            appCard.Child = appCol;
            Grid.SetColumn(appCard, 0);
            midGrid.Children.Add(appCard);

            Border permCard = MakeCard(new Thickness(0));
            StackPanel permCol = new StackPanel();
            permCol.Children.Add(MakeSectionHeader("Permissions"));
            _chkPermNet = MakeCheckBox("PermInternet");
            _chkPermCam = MakeCheckBox("PermCamera");
            _chkPermMic = MakeCheckBox("PermAudio");
            _chkPermLoc = MakeCheckBox("PermLocation");
            _chkPermVib = MakeCheckBox("PermVibrate");
            permCol.Children.Add(_chkPermNet);
            permCol.Children.Add(_chkPermCam);
            permCol.Children.Add(_chkPermMic);
            permCol.Children.Add(_chkPermLoc);
            permCol.Children.Add(_chkPermVib);

            Border keyBox = new Border
            {
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1)
            };
            keyBox.SetResourceReference(Border.BackgroundProperty, "CodeBgBrush");
            keyBox.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            StackPanel kc = new StackPanel();
            kc.Children.Add(MakeSectionHeader("SigningTitle"));
            TextBlock kInfo = MakeMutedLabel("SigningInfo");
            kInfo.TextWrapping = TextWrapping.Wrap;
            kc.Children.Add(kInfo);
            _lblCertFp = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
            _lblCertFp.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            kc.Children.Add(_lblCertFp);
            keyBox.Child = kc;
            permCol.Children.Add(keyBox);

            permCard.Child = permCol;
            Grid.SetColumn(permCard, 2);
            midGrid.Children.Add(permCard);
            sp.Children.Add(midGrid);

            _btnSaveConfig = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 42, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 240 };
            AttachSpotlightOnLoad(_btnSaveConfig);
            _btnSaveConfig.Click += delegate { SaveProjectConfigFromUi(true); };
            sp.Children.Add(_btnSaveConfig);

            sv.Content = sp;
            g.Children.Add(sv);
            return g;
        }

        // --- TAB 3: BUILD & VERSION UPDATES ---
        private Grid BuildBuildView()
        {
            Grid g = new Grid { Visibility = Visibility.Collapsed };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border verCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel vc = new StackPanel();

            DockPanel hdrRow = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            TextBlock vh = MakeSectionHeader("VersionUpdateCard");
            vh.Margin = new Thickness(0);
            DockPanel.SetDock(vh, Dock.Left);
            hdrRow.Children.Add(vh);
            Border vBadge = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                CornerRadius = new CornerRadius(999),
                Padding = new Thickness(10, 3, 10, 3),
                Background = new SolidColorBrush(Color.FromArgb(32, 16, 185, 129)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 52, 211, 153)),
                BorderThickness = new Thickness(1)
            };
            _lblVerHeroBadge = new TextBlock { FontSize = 12, FontWeight = FontWeights.Bold };
            _lblVerHeroBadge.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            Typography.SetNumeralAlignment(_lblVerHeroBadge, FontNumeralAlignment.Tabular);
            vBadge.Child = _lblVerHeroBadge;
            hdrRow.Children.Add(vBadge);
            vc.Children.Add(hdrRow);

            Grid fields = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel f1 = new StackPanel(); f1.Children.Add(MakeMutedLabel("VersionName")); _tbVerName = MakeInputBox("1.0"); Typography.SetNumeralAlignment(_tbVerName, FontNumeralAlignment.Tabular); f1.Children.Add(_tbVerName);
            StackPanel f2 = new StackPanel(); f2.Children.Add(MakeMutedLabel("VersionCode")); _tbVerCode = MakeInputBox("1"); Typography.SetNumeralAlignment(_tbVerCode, FontNumeralAlignment.Tabular); f2.Children.Add(_tbVerCode);
            Grid.SetColumn(f1, 0); Grid.SetColumn(f2, 2);
            fields.Children.Add(f1); fields.Children.Add(f2);

            _btnBumpMinor = new Button { Style = (Style)Resources["AliveBtn"], VerticalAlignment = VerticalAlignment.Bottom, Height = 34 };
            _btnBumpMinor.Click += delegate { BumpCurrentVersion(false); };
            Grid.SetColumn(_btnBumpMinor, 4);
            fields.Children.Add(_btnBumpMinor);

            _btnBumpMajor = new Button { Style = (Style)Resources["AliveBtn"], VerticalAlignment = VerticalAlignment.Bottom, Height = 34 };
            _btnBumpMajor.Click += delegate { BumpCurrentVersion(true); };
            Grid.SetColumn(_btnBumpMajor, 6);
            fields.Children.Add(_btnBumpMajor);
            vc.Children.Add(fields);

            // Big Build CTA Row
            Grid ctaRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            ctaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.2, GridUnitType.Star) });
            ctaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            ctaRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _btnBuildApk = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 46, FontSize = 14.5 };
            AttachSpotlightOnLoad(_btnBuildApk);
            _btnBuildApk.Click += delegate { StartBuildAsync(false); };
            Grid.SetColumn(_btnBuildApk, 0);
            ctaRow.Children.Add(_btnBuildApk);

            _btnBumpAndBuild = new Button { Style = (Style)Resources["AliveBtn"], Height = 46, FontSize = 13.5 };
            AttachSpotlightOnLoad(_btnBumpAndBuild);
            _btnBumpAndBuild.Click += delegate { StartBuildAsync(true); };
            Grid.SetColumn(_btnBumpAndBuild, 2);
            ctaRow.Children.Add(_btnBumpAndBuild);
            vc.Children.Add(ctaRow);

            _buildProgress = new ProgressBar
            {
                Height = 6,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 6)
            };
            vc.Children.Add(_buildProgress);

            _lblBuildStatus = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold };
            _lblBuildStatus.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            vc.Children.Add(_lblBuildStatus);

            verCard.Child = vc;
            Grid.SetRow(verCard, 0);
            g.Children.Add(verCard);

            // Bottom split: Build History (1.3*) + Pipeline Log (1*)
            Grid bot = new Grid();
            bot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.35, GridUnitType.Star) });
            bot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            bot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border histCard = MakeCard(new Thickness(0));
            DockPanel hDock = new DockPanel();
            TextBlock hHdr = MakeSectionHeader("BuildHistory");
            DockPanel.SetDock(hHdr, Dock.Top);
            hDock.Children.Add(hHdr);
            ScrollViewer hsv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _buildHistoryPanel = new StackPanel();
            hsv.Content = _buildHistoryPanel;
            hDock.Children.Add(hsv);
            histCard.Child = hDock;
            Grid.SetColumn(histCard, 0);
            bot.Children.Add(histCard);

            Border logCard = MakeCard(new Thickness(0));
            DockPanel lDock = new DockPanel();
            TextBlock lHdr = MakeSectionHeader("BuildLog");
            DockPanel.SetDock(lHdr, Dock.Top);
            lDock.Children.Add(lHdr);
            _tbBuildLog = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(10),
                BorderThickness = new Thickness(1)
            };
            _tbBuildLog.SetResourceReference(TextBox.BackgroundProperty, "CodeBgBrush");
            _tbBuildLog.SetResourceReference(TextBox.ForegroundProperty, "MutedBrush");
            _tbBuildLog.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            lDock.Children.Add(_tbBuildLog);
            logCard.Child = lDock;
            Grid.SetColumn(logCard, 2);
            bot.Children.Add(logCard);

            Grid.SetRow(bot, 1);
            g.Children.Add(bot);
            return g;
        }

        // --- TAB 4: LIVE MOBILE PREVIEW ---
        private Grid BuildPreviewView()
        {
            Grid g = new Grid { Visibility = Visibility.Collapsed };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border bar = MakeCard(new Thickness(0, 0, 0, 12));
            DockPanel bd = new DockPanel();
            TextBlock ph = MakeSectionHeader("PreviewHeader");
            ph.Margin = new Thickness(0);
            ph.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(ph, Dock.Left);
            bd.Children.Add(ph);

            StackPanel pBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _btnPrevRefresh = new Button { Style = (Style)Resources["AliveBtn"], Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            _btnPrevRefresh.Click += delegate { RefreshLivePreview(); };
            _btnPrevRotate = new Button { Style = (Style)Resources["AliveBtn"], Height = 32, Margin = new Thickness(0, 0, 8, 0) };
            _btnPrevRotate.Click += delegate
            {
                _previewLandscape = !_previewLandscape;
                _phoneFrame.Width = _previewLandscape ? 640 : 350;
                _phoneFrame.Height = _previewLandscape ? 360 : 580;
            };
            _btnPrevBrowser = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 32 };
            _btnPrevBrowser.Click += delegate
            {
                SaveActiveCodeSilent();
                if (!string.IsNullOrEmpty(_previewServer.BaseUrl))
                {
                    try { Process.Start(_previewServer.BaseUrl); } catch { }
                }
            };
            pBtns.Children.Add(_btnPrevRefresh);
            pBtns.Children.Add(_btnPrevRotate);
            pBtns.Children.Add(_btnPrevBrowser);
            bd.Children.Add(pBtns);
            bar.Child = bd;
            Grid.SetRow(bar, 0);
            g.Children.Add(bar);

            ScrollViewer pScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _phoneFrame = new Border
            {
                Width = 350,
                Height = 580,
                CornerRadius = new CornerRadius(26),
                Padding = new Thickness(10),
                Background = new SolidColorBrush(Color.FromRgb(18, 22, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)),
                BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel screen = new DockPanel();
            _phoneStatusBar = new Border
            {
                Height = 26,
                CornerRadius = new CornerRadius(14, 14, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(11, 17, 16)),
                Padding = new Thickness(12, 0, 12, 0)
            };
            DockPanel.SetDock(_phoneStatusBar, Dock.Top);
            _phoneStatusTitle = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
            _phoneStatusBar.Child = _phoneStatusTitle;
            screen.Children.Add(_phoneStatusBar);

            _previewBrowser = new WebBrowser();
            screen.Children.Add(_previewBrowser);
            _phoneFrame.Child = screen;
            pScroll.Content = _phoneFrame;
            Grid.SetRow(pScroll, 1);
            g.Children.Add(pScroll);
            return g;
        }

        // --- TAB 5: SETTINGS (RU/EN lives strictly here!) ---
        private Grid BuildSettingsView()
        {
            Grid g = new Grid { Visibility = Visibility.Collapsed };
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel sp = new StackPanel { MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Left };

            TextBlock title = new TextBlock { FontSize = 20, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 14), Tag = "SettingsTitle" };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            sp.Children.Add(title);

            // Language Card (concentric neutral-glass segment)
            Border langCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel lc = new StackPanel();
            lc.Children.Add(MakeSectionHeader("LangSection"));
            Border segWrap = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(3),
                HorizontalAlignment = HorizontalAlignment.Left,
                BorderThickness = new Thickness(1)
            };
            segWrap.SetResourceReference(Border.BackgroundProperty, "CodeBgBrush");
            segWrap.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            StackPanel segRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnLangRu = new Button { Style = (Style)Resources["AliveBtn"], Content = "Русский", Height = 32, MinWidth = 110, Margin = new Thickness(0, 0, 4, 0) };
            _btnLangEn = new Button { Style = (Style)Resources["AliveBtn"], Content = "English", Height = 32, MinWidth = 110 };
            _btnLangRu.Click += delegate { ChangeLanguage("ru"); };
            _btnLangEn.Click += delegate { ChangeLanguage("en"); };
            segRow.Children.Add(_btnLangRu);
            segRow.Children.Add(_btnLangEn);
            segWrap.Child = segRow;
            lc.Children.Add(segWrap);
            langCard.Child = lc;
            sp.Children.Add(langCard);

            // Theme Card
            Border themeCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel tc = new StackPanel();
            tc.Children.Add(MakeSectionHeader("ThemeSection"));
            StackPanel tRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnThemeDark = new Button { Style = (Style)Resources["AliveBtn"], Height = 34, Margin = new Thickness(0, 0, 8, 0) };
            _btnThemeLight = new Button { Style = (Style)Resources["AliveBtn"], Height = 34 };
            _btnThemeDark.Click += delegate { ChangeTheme("dark"); };
            _btnThemeLight.Click += delegate { ChangeTheme("light"); };
            tRow.Children.Add(_btnThemeDark);
            tRow.Children.Add(_btnThemeLight);
            tc.Children.Add(tRow);
            themeCard.Child = tc;
            sp.Children.Add(themeCard);

            // Storage & Project Actions Card
            Border storCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel sc = new StackPanel();
            sc.Children.Add(MakeSectionHeader("FoldersSection"));
            WrapPanel sRow = new WrapPanel();
            _btnOpenProjectsDir = new Button { Style = (Style)Resources["AliveBtn"], Margin = new Thickness(0, 0, 8, 8) };
            _btnOpenProjectsDir.Click += delegate { try { Process.Start("explorer.exe", _pm.ProjectsRoot); } catch { } };
            _btnExportZip = new Button { Style = (Style)Resources["AliveBtn"], Margin = new Thickness(0, 0, 8, 8) };
            _btnExportZip.Click += delegate { ExportProjectZipFlow(); };
            _btnDupPrj = new Button { Style = (Style)Resources["AliveBtn"], Margin = new Thickness(0, 0, 8, 8) };
            _btnDupPrj.Click += delegate
            {
                if (_current == null) return;
                ProjectData copy = _pm.DuplicateProject(_current);
                RefreshProjects(copy.id);
                ShowToast(copy.appName);
            };
            _btnDelPrj = new Button { Style = (Style)Resources["DangerBtn"], Margin = new Thickness(0, 0, 0, 8) };
            _btnDelPrj.Click += delegate { DeleteCurrentProjectFlow(); };
            sRow.Children.Add(_btnOpenProjectsDir);
            sRow.Children.Add(_btnExportZip);
            sRow.Children.Add(_btnDupPrj);
            sRow.Children.Add(_btnDelPrj);
            sc.Children.Add(sRow);
            storCard.Child = sc;
            sp.Children.Add(storCard);

            // Anonymous Diagnostics (Opt-In, default OFF) Card
            Border telCard = MakeCard(new Thickness(0, 0, 0, 12));
            StackPanel telCol = new StackPanel();
            telCol.Children.Add(MakeSectionHeader("TelemetrySection"));
            _chkTelemetryOptIn = MakeCheckBox("TelemetryToggle");
            _chkTelemetryOptIn.IsChecked = _settings.telemetryEnabled;
            _chkTelemetryOptIn.Click += delegate
            {
                bool on = _chkTelemetryOptIn.IsChecked == true;
                string nextId;
                TelemetryClient.SetEnabled(on, out nextId);
                _settings.telemetryEnabled = on;
                _settings.installId = nextId;
                _pm.SaveSettings(_settings);
                ShowToast(Lang.T("Saved"));
            };
            telCol.Children.Add(_chkTelemetryOptIn);
            TextBlock telSub = MakeMutedLabel("TelemetrySub");
            telSub.TextWrapping = TextWrapping.Wrap;
            telSub.Margin = new Thickness(24, 2, 0, 10);
            telCol.Children.Add(telSub);
            _btnTelemetryPreview = new Button { Style = (Style)Resources["AliveBtn"], Height = 32, HorizontalAlignment = HorizontalAlignment.Left };
            _btnTelemetryPreview.Click += delegate
            {
                Dialogs.ShowJsonPreviewDialog(this, Lang.T("TelemetryPreviewTitle"), TelemetryClient.BuildSampleJson(), _settings.theme != "light");
            };
            telCol.Children.Add(_btnTelemetryPreview);
            telCard.Child = telCol;
            sp.Children.Add(telCard);

            // Updates & About Card
            Border aboutCard = MakeCard(new Thickness(0));
            StackPanel ac = new StackPanel();
            ac.Children.Add(MakeSectionHeader("UpdatesSection"));
            TextBlock aboutDesc = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 0, 0, 12), Tag = "AboutText" };
            aboutDesc.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            ac.Children.Add(aboutDesc);

            StackPanel uRow = new StackPanel { Orientation = Orientation.Horizontal };
            _btnCheckUpdates = new Button { Style = (Style)Resources["PrimaryBtn"], Height = 36, Margin = new Thickness(0, 0, 12, 0) };
            _btnCheckUpdates.Click += delegate { CheckUpdatesAsync(); };
            _lblUpdateInfo = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
            _lblUpdateInfo.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            uRow.Children.Add(_btnCheckUpdates);
            uRow.Children.Add(_lblUpdateInfo);
            ac.Children.Add(uRow);
            aboutCard.Child = ac;
            sp.Children.Add(aboutCard);

            sv.Content = sp;
            g.Children.Add(sv);
            return g;
        }

        // --- LOGIC & STATE MANAGEMENT ---

        private void SwitchTab(string tab)
        {
            SaveActiveCodeSilent();
            _activeTab = tab;
            _viewCode.Visibility = tab == "code" ? Visibility.Visible : Visibility.Collapsed;
            _viewConfig.Visibility = tab == "config" ? Visibility.Visible : Visibility.Collapsed;
            _viewBuild.Visibility = tab == "build" ? Visibility.Visible : Visibility.Collapsed;
            _viewPreview.Visibility = tab == "preview" ? Visibility.Visible : Visibility.Collapsed;
            _viewSettings.Visibility = tab == "settings" ? Visibility.Visible : Visibility.Collapsed;

            HighlightTab(_tabCode, tab == "code");
            HighlightTab(_tabConfig, tab == "config");
            HighlightTab(_tabBuild, tab == "build");
            HighlightTab(_tabPreview, tab == "preview");

            if (tab == "preview") RefreshLivePreview();
            if (tab == "build") PopulateBuildTab();
        }

        private void HighlightTab(Button b, bool active)
        {
            if (active)
            {
                b.Background = new SolidColorBrush(Color.FromArgb(44, 16, 185, 129));
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(115, 52, 211, 153));
            }
            else
            {
                b.SetResourceReference(Button.BackgroundProperty, "GlassBtnBg");
                b.BorderBrush = (Brush)Resources["GlassBorderSpecular"];
            }
        }

        private void RefreshProjects(string selectId)
        {
            _projects = _pm.ListProjects();
            if (_projects.Count == 0)
            {
                ProjectData starter = _pm.CreateProject("Neon Clicker", "clicker");
                _projects.Add(starter);
            }
            ProjectData target = null;
            if (!string.IsNullOrEmpty(selectId))
            {
                foreach (ProjectData p in _projects) if (p.id == selectId) { target = p; break; }
            }
            if (target == null && _current != null)
            {
                foreach (ProjectData p in _projects) if (p.id == _current.id) { target = p; break; }
            }
            SelectProject(target ?? _projects[0]);
        }

        private void SelectProject(ProjectData proj)
        {
            SaveActiveCodeSilent();
            _current = proj;
            _settings.lastProjectId = proj.id;
            _pm.SaveSettings(_settings);

            _hdrActivePill.Text = proj.appName + " · v" + proj.versionName;
            _previewServer.Start(_pm.GetWwwDir(proj.id));
            _previewServer.SetRoot(_pm.GetWwwDir(proj.id));

            RenderProjectList();
            PopulateCodeTab();
            PopulateConfigTab();
            PopulateBuildTab();
            if (_activeTab == "preview") RefreshLivePreview();
        }

        private void RenderProjectList()
        {
            _projectListPanel.Children.Clear();
            string q = (_tbSearch.Text ?? "").Trim().ToLowerInvariant();
            int shown = 0;
            foreach (ProjectData p in _projects)
            {
                if (!string.IsNullOrEmpty(q) &&
                    !(p.appName ?? "").ToLowerInvariant().Contains(q) &&
                    !(p.packageId ?? "").ToLowerInvariant().Contains(q)) continue;
                shown++;
                ProjectData item = p;
                bool isSel = _current != null && _current.id == item.id;

                Border card = new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10),
                    Margin = new Thickness(0, 0, 0, 7),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1),
                    Background = isSel
                        ? new SolidColorBrush(Color.FromArgb(38, 16, 185, 129))
                        : (Brush)Resources["SurfaceBrush"],
                    BorderBrush = isSel
                        ? new SolidColorBrush(Color.FromArgb(140, 52, 211, 153))
                        : (Brush)Resources["BorderBrush"]
                };

                Grid cg = new Grid();
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                cg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                Border icBd = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(10), ClipToBounds = true };
                icBd.Child = new Image { Source = LoadImageNoLock(_pm.GetIconPath(item.id)), Stretch = Stretch.UniformToFill };
                Grid.SetColumn(icBd, 0);
                cg.Children.Add(icBd);

                StackPanel meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                DockPanel r1 = new DockPanel();
                TextBlock verTxt = new TextBlock { Text = "v" + item.versionName, FontSize = 11, FontWeight = FontWeights.Bold };
                verTxt.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
                Typography.SetNumeralAlignment(verTxt, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(verTxt, Dock.Right);
                r1.Children.Add(verTxt);

                TextBlock nameTxt = new TextBlock { Text = item.appName, FontSize = 13.2, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
                nameTxt.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                r1.Children.Add(nameTxt);
                meta.Children.Add(r1);

                TextBlock pkgTxt = new TextBlock { Text = item.packageId, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
                pkgTxt.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                meta.Children.Add(pkgTxt);
                Grid.SetColumn(meta, 2);
                cg.Children.Add(meta);
                card.Child = cg;

                card.MouseLeftButtonUp += delegate { SelectProject(item); };

                // Right-click ContextMenu
                ContextMenu cm = new ContextMenu();
                MenuItem miDup = new MenuItem { Header = Lang.T("DuplicateProject") };
                miDup.Click += delegate { ProjectData cp = _pm.DuplicateProject(item); RefreshProjects(cp.id); };
                MenuItem miExp = new MenuItem { Header = Lang.T("ExportProjectZip") };
                miExp.Click += delegate { SelectProject(item); ExportProjectZipFlow(); };
                MenuItem miOpen = new MenuItem { Header = Lang.T("OpenApkFolder") };
                miOpen.Click += delegate { try { Process.Start("explorer.exe", _pm.GetProjectDir(item.id)); } catch { } };
                MenuItem miDel = new MenuItem { Header = Lang.T("DeleteProject") };
                miDel.Click += delegate { SelectProject(item); DeleteCurrentProjectFlow(); };
                cm.Items.Add(miDup); cm.Items.Add(miExp); cm.Items.Add(miOpen); cm.Items.Add(new Separator()); cm.Items.Add(miDel);
                card.ContextMenu = cm;

                _projectListPanel.Children.Add(card);
            }
            _lblProjectsCount.Text = Lang.PluralProjects(shown);
        }

        private void PopulateCodeTab()
        {
            if (_current == null) return;
            _suppressUiEvents = true;
            bool isUrl = _current.mode == "url";
            HighlightTab(_btnModeLocal, !isUrl);
            HighlightTab(_btnModeUrl, isUrl);
            _urlPanel.Visibility = isUrl ? Visibility.Visible : Visibility.Collapsed;
            _tbStartUrl.Text = _current.startUrl ?? "";

            List<string> files = _pm.ListWwwFiles(_current.id);
            _lbFiles.Items.Clear();
            foreach (string f in files) _lbFiles.Items.Add(f);
            if (!files.Contains(_activeWwwFile)) _activeWwwFile = files.Count > 0 ? files[0] : "index.html";
            _lbFiles.SelectedItem = _activeWwwFile;
            _suppressUiEvents = false;
            LoadActiveFileContent();
        }

        private void LoadActiveFileContent()
        {
            if (_current == null) return;
            _tbCode.Text = _pm.ReadWwwFile(_current.id, _activeWwwFile);
            UpdateEditorStats();
        }

        private void UpdateEditorStats()
        {
            string txt = _tbCode.Text ?? "";
            int lines = txt.Length == 0 ? 0 : txt.Split('\n').Length;
            _lblEditorStats.Text = _activeWwwFile + "  ·  " + string.Format(Lang.T("LinesChars"), lines, txt.Length);
        }

        private void SaveActiveCodeSilent()
        {
            if (_current == null || string.IsNullOrEmpty(_activeWwwFile) || _tbCode == null) return;
            try
            {
                string ext = (System.IO.Path.GetExtension(_activeWwwFile) ?? "").ToLowerInvariant();
                if (ext == ".png" || ext == ".jpg" || ext == ".webp" || ext == ".mp3" || ext == ".mp4" || ext == ".woff2") return;
                _pm.WriteWwwFile(_current.id, _activeWwwFile, _tbCode.Text);
            }
            catch { }
        }

        private void SetSourceMode(string mode)
        {
            if (_current == null) return;
            _current.mode = mode;
            _pm.SaveProject(_current);
            PopulateCodeTab();
        }

        private void PopulateConfigTab()
        {
            if (_current == null) return;
            _tbAppName.Text = _current.appName ?? "";
            _tbPkgId.Text = _current.packageId ?? "";
            _tbIconSymbol.Text = string.IsNullOrEmpty(_current.appName) ? "A" : _current.appName.Substring(0, 1).ToUpperInvariant();
            RefreshIconPreview();

            _cbOrient.Items.Clear();
            _cbOrient.Items.Add(new ComboBoxItem { Content = Lang.T("OrientAuto"), Tag = "auto" });
            _cbOrient.Items.Add(new ComboBoxItem { Content = Lang.T("OrientPortrait"), Tag = "portrait" });
            _cbOrient.Items.Add(new ComboBoxItem { Content = Lang.T("OrientLandscape"), Tag = "landscape" });
            _cbOrient.SelectedIndex = _current.orientation == "portrait" ? 1 : (_current.orientation == "landscape" ? 2 : 0);

            _tbStatusColor.Text = _current.statusBarColor ?? "#0B1110";
            _tbNavColor.Text = _current.navBarColor ?? "#0B1110";
            _tbSplashColor.Text = _current.splashColor ?? "#0B1110";
            _chkFull.IsChecked = _current.fullscreen;
            _chkSplash.IsChecked = _current.splashEnabled;
            _chkKeep.IsChecked = _current.keepScreenOn;
            _chkZoom.IsChecked = _current.zoomEnabled;
            _chkBack.IsChecked = _current.backButtonHistory;

            _chkPermNet.IsChecked = _current.permInternet;
            _chkPermCam.IsChecked = _current.permCamera;
            _chkPermMic.IsChecked = _current.permAudio;
            _chkPermLoc.IsChecked = _current.permLocation;
            _chkPermVib.IsChecked = _current.permVibrate;
            _lblCertFp.Text = _current.certFingerprint ?? "";
        }

        private void SaveProjectConfigFromUi(bool notify)
        {
            if (_current == null) return;
            _current.appName = string.IsNullOrWhiteSpace(_tbAppName.Text) ? "My App" : _tbAppName.Text.Trim();
            _current.packageId = ProjectManager.SanitizePackageId(_tbPkgId.Text);
            _tbPkgId.Text = _current.packageId;

            ComboBoxItem ori = _cbOrient.SelectedItem as ComboBoxItem;
            _current.orientation = ori != null ? (string)ori.Tag : "auto";
            _current.statusBarColor = string.IsNullOrWhiteSpace(_tbStatusColor.Text) ? "#0B1110" : _tbStatusColor.Text.Trim();
            _current.navBarColor = string.IsNullOrWhiteSpace(_tbNavColor.Text) ? "#0B1110" : _tbNavColor.Text.Trim();
            _current.splashColor = string.IsNullOrWhiteSpace(_tbSplashColor.Text) ? "#0B1110" : _tbSplashColor.Text.Trim();
            _current.fullscreen = _chkFull.IsChecked == true;
            _current.splashEnabled = _chkSplash.IsChecked == true;
            _current.keepScreenOn = _chkKeep.IsChecked == true;
            _current.zoomEnabled = _chkZoom.IsChecked == true;
            _current.backButtonHistory = _chkBack.IsChecked == true;

            _current.permInternet = _chkPermNet.IsChecked == true;
            _current.permCamera = _chkPermCam.IsChecked == true;
            _current.permAudio = _chkPermMic.IsChecked == true;
            _current.permLocation = _chkPermLoc.IsChecked == true;
            _current.permVibrate = _chkPermVib.IsChecked == true;

            if (!string.IsNullOrWhiteSpace(_tbVerName.Text)) _current.versionName = _tbVerName.Text.Trim();
            int vc;
            if (int.TryParse(_tbVerCode.Text, out vc) && vc > 0) _current.versionCode = vc;

            _pm.SaveProject(_current);
            _hdrActivePill.Text = _current.appName + " · v" + _current.versionName;
            RenderProjectList();
            PopulateBuildTab();
            if (notify) ShowToast(Lang.T("Saved"));
        }

        private void PopulateBuildTab()
        {
            if (_current == null) return;
            _tbVerName.Text = _current.versionName;
            _tbVerCode.Text = _current.versionCode.ToString();
            _lblVerHeroBadge.Text = "v" + _current.versionName + "  ·  code " + _current.versionCode;
            _btnBuildApk.Content = string.Format(Lang.T("BuildApkNow"), _current.versionName);

            if (_current.builds != null && _current.builds.Count > 0 && string.IsNullOrWhiteSpace(_tbBuildLog.Text))
            {
                BuildRecord last = _current.builds[0];
                _tbBuildLog.Text =
                    "1/6 Loaded Android runtime shell (API 24-34)\r\n" +
                    "2/6 Patched AndroidManifest.xml (" + last.packageId + " v" + last.versionName + " #" + last.versionCode + ")\r\n" +
                    "3/6 Generated Android mipmap icons (mdpi..xxxhdpi)\r\n" +
                    "4/6 Bundled runtime config & assets/www/\r\n" +
                    "5/6 Built v1 JAR manifest & 4-byte aligned ZIP\r\n" +
                    "6/6 Signed APK Signature Scheme v2 (RSA-2048 SHA-256)\r\n" +
                    "✓ " + last.fileName + " (" + FormatBytes(last.size) + ") in " + last.elapsedMs + " ms\r\n" +
                    "SHA-256: " + last.sha256;
                _buildProgress.Value = 100;
            }

            _buildHistoryPanel.Children.Clear();
            if (_current.builds == null || _current.builds.Count == 0)
            {
                TextBlock empty = new TextBlock { Text = Lang.T("NoBuildsYet"), TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 8, 0, 0) };
                empty.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                _buildHistoryPanel.Children.Add(empty);
                return;
            }

            foreach (BuildRecord b in _current.builds)
            {
                BuildRecord rec = b;
                Border row = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(12),
                    Margin = new Thickness(0, 0, 0, 8),
                    BorderThickness = new Thickness(1)
                };
                row.SetResourceReference(Border.BackgroundProperty, "CodeBgBrush");
                row.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

                StackPanel rc = new StackPanel();
                DockPanel top = new DockPanel();
                TextBlock badge = new TextBlock { Text = "v" + rec.versionName + " (#" + rec.versionCode + ")", FontSize = 12, FontWeight = FontWeights.Bold };
                badge.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
                Typography.SetNumeralAlignment(badge, FontNumeralAlignment.Tabular);
                DockPanel.SetDock(badge, Dock.Right);
                top.Children.Add(badge);

                TextBlock fn = new TextBlock { Text = rec.fileName, FontSize = 13.5, FontWeight = FontWeights.SemiBold };
                fn.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                top.Children.Add(fn);
                rc.Children.Add(top);

                TextBlock meta = new TextBlock
                {
                    Text = FormatBytes(rec.size) + "  ·  " + rec.builtAt + "  ·  " + rec.elapsedMs + " ms  ·  v1+v2 RSA-2048",
                    FontSize = 11.5,
                    Margin = new Thickness(0, 3, 0, 4)
                };
                meta.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                Typography.SetNumeralAlignment(meta, FontNumeralAlignment.Tabular);
                rc.Children.Add(meta);

                TextBlock sha = new TextBlock { Text = "SHA-256: " + rec.sha256, FontFamily = new FontFamily("Consolas"), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
                sha.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                rc.Children.Add(sha);

                StackPanel acts = new StackPanel { Orientation = Orientation.Horizontal };
                Button bOpen = new Button { Style = (Style)Resources["AliveBtn"], Height = 30, Content = Lang.T("OpenApkFolder"), Margin = new Thickness(0, 0, 8, 0) };
                bOpen.Click += delegate
                {
                    try
                    {
                        if (File.Exists(rec.fullPath)) Process.Start("explorer.exe", "/select,\"" + rec.fullPath + "\"");
                        else Process.Start("explorer.exe", _pm.GetBuildsDir(_current.id));
                    }
                    catch { }
                };
                Button bSha = new Button { Style = (Style)Resources["AliveBtn"], Height = 30, Content = Lang.T("CopySha") };
                bSha.Click += delegate { Clipboard.SetText(rec.sha256 ?? ""); ShowToast(Lang.T("Copied")); };
                acts.Children.Add(bOpen);
                acts.Children.Add(bSha);
                rc.Children.Add(acts);

                row.Child = rc;
                _buildHistoryPanel.Children.Add(row);
            }
        }

        private void BumpCurrentVersion(bool major)
        {
            if (_current == null) return;
            SaveProjectConfigFromUi(false);
            ProjectManager.BumpVersion(_current, major);
            _pm.SaveProject(_current);
            _hdrActivePill.Text = _current.appName + " · v" + _current.versionName;
            RenderProjectList();
            PopulateBuildTab();
            ShowToast("v" + _current.versionName + " (code " + _current.versionCode + ")");
        }

        private void StartBuildAsync(bool bumpMinorFirst)
        {
            if (_isBuilding || _current == null) return;
            SaveActiveCodeSilent();
            SaveProjectConfigFromUi(false);
            if (bumpMinorFirst)
            {
                ProjectManager.BumpVersion(_current, false);
                _pm.SaveProject(_current);
                PopulateBuildTab();
                RenderProjectList();
            }

            _isBuilding = true;
            _btnBuildApk.IsEnabled = false;
            _btnBumpAndBuild.IsEnabled = false;
            _buildProgress.IsIndeterminate = true;
            _lblBuildStatus.Text = Lang.T("BuildingNow");
            _tbBuildLog.Text = "";

            ProjectData target = _current;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    BuildRecord rec = _pm.BuildAndRecord(target, _settings.customBuildsDir, delegate(string line)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            _tbBuildLog.AppendText(line + Environment.NewLine);
                            _tbBuildLog.ScrollToEnd();
                        }));
                    });
                    TelemetryClient.TrackEventAsync("op", "build_apk", null, rec.elapsedMs, true, TelemetryClient.CollectToolState(target.mode));

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isBuilding = false;
                        _btnBuildApk.IsEnabled = true;
                        _btnBumpAndBuild.IsEnabled = true;
                        _buildProgress.IsIndeterminate = false;
                        _buildProgress.Value = 100;
                        _lblBuildStatus.Text = string.Format(Lang.T("BuildSuccess"), rec.elapsedMs) + "  →  " + rec.fileName;
                        PopulateBuildTab();
                        ShowToast(rec.fileName);
                    }));
                }
                catch (Exception ex)
                {
                    TelemetryClient.TrackEventAsync("error", "build_apk", ex, 0, false, TelemetryClient.CollectToolState(target.mode));
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        _isBuilding = false;
                        _btnBuildApk.IsEnabled = true;
                        _btnBumpAndBuild.IsEnabled = true;
                        _buildProgress.IsIndeterminate = false;
                        _buildProgress.Value = 0;
                        _lblBuildStatus.Text = "Error: " + ex.Message;
                        _tbBuildLog.AppendText("ERROR: " + ex + Environment.NewLine);
                    }));
                }
            });
        }

        private void RefreshLivePreview()
        {
            if (_current == null) return;
            SaveActiveCodeSilent();
            _phoneStatusTitle.Text = _current.appName + "  ·  v" + _current.versionName;
            try
            {
                _phoneStatusBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_current.statusBarColor ?? "#0B1110"));
            }
            catch { }

            try
            {
                if (_current.mode == "url" && !string.IsNullOrWhiteSpace(_current.startUrl))
                {
                    _previewBrowser.Navigate(_current.startUrl);
                }
                else if (!string.IsNullOrEmpty(_previewServer.BaseUrl))
                {
                    _previewBrowser.Navigate(_previewServer.BaseUrl + "index.html?t=" + DateTime.UtcNow.Ticks);
                }
            }
            catch { }
        }

        // --- FLOWS ---

        private void CreateNewProjectFlow()
        {
            Dialogs.NewProjectResult r = Dialogs.ShowNewProjectDialog(this, _settings.theme != "light");
            if (r == null) return;
            ProjectData p = _pm.CreateProject(r.AppName, r.TemplateKey);
            RefreshProjects(p.id);
            SwitchTab("code");
        }

        private void AddWwwFileFlow()
        {
            if (_current == null) return;
            string name = Dialogs.ShowPrompt(this, Lang.T("AddFile"), Lang.T("NewFilePrompt"), "app.js", _settings.theme != "light");
            if (string.IsNullOrWhiteSpace(name)) return;
            _pm.WriteWwwFile(_current.id, name, "");
            _activeWwwFile = name.Replace('\\', '/');
            PopulateCodeTab();
        }

        private void ImportSingleFileFlow()
        {
            if (_current == null) return;
            OpenFileDialog ofd = new OpenFileDialog { Multiselect = true, Filter = "Web files|*.html;*.htm;*.css;*.js;*.json;*.png;*.jpg;*.svg;*.webp;*.mp3;*.wav|All files|*.*" };
            if (ofd.ShowDialog(this) != true) return;
            foreach (string f in ofd.FileNames)
            {
                string dst = System.IO.Path.Combine(_pm.GetWwwDir(_current.id), System.IO.Path.GetFileName(f));
                File.Copy(f, dst, true);
                _activeWwwFile = System.IO.Path.GetFileName(f);
            }
            PopulateCodeTab();
            ShowToast(Lang.T("Saved"));
        }

        private void ImportFolderFlow()
        {
            if (_current == null) return;
            using (System.Windows.Forms.FolderBrowserDialog fbd = new System.Windows.Forms.FolderBrowserDialog())
            {
                if (fbd.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                int n = _pm.ImportFolderIntoWww(_current.id, fbd.SelectedPath);
                PopulateCodeTab();
                ShowToast("+" + n);
            }
        }

        private void ImportWwwZipFlow()
        {
            if (_current == null) return;
            OpenFileDialog ofd = new OpenFileDialog { Filter = "ZIP archives|*.zip" };
            if (ofd.ShowDialog(this) != true) return;
            int n = _pm.ImportZipIntoWww(_current.id, ofd.FileName);
            PopulateCodeTab();
            ShowToast("+" + n);
        }

        private void DeleteActiveFileFlow()
        {
            if (_current == null || string.Equals(_activeWwwFile, "index.html", StringComparison.OrdinalIgnoreCase)) return;
            _pm.DeleteWwwFile(_current.id, _activeWwwFile);
            _activeWwwFile = "index.html";
            PopulateCodeTab();
        }

        private void UploadIconFlow()
        {
            if (_current == null) return;
            OpenFileDialog ofd = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.ico" };
            if (ofd.ShowDialog(this) != true) return;
            _pm.SetCustomIcon(_current.id, ofd.FileName);
            RefreshIconPreview();
            RenderProjectList();
            ShowToast(Lang.T("Saved"));
        }

        private void ExportProjectZipFlow()
        {
            if (_current == null) return;
            SaveActiveCodeSilent();
            SaveProjectConfigFromUi(false);
            SaveFileDialog sfd = new SaveFileDialog
            {
                FileName = ProjectManager.Slugify(_current.appName) + ".apkforge.zip",
                Filter = "ApkForge Project|*.apkforge.zip|ZIP|*.zip"
            };
            if (sfd.ShowDialog(this) != true) return;
            _pm.ExportProjectZip(_current.id, sfd.FileName);
            ShowToast(System.IO.Path.GetFileName(sfd.FileName));
        }

        private void ImportProjectZipFlow()
        {
            OpenFileDialog ofd = new OpenFileDialog { Filter = "ApkForge Project|*.apkforge.zip;*.zip" };
            if (ofd.ShowDialog(this) != true) return;
            try
            {
                ProjectData p = _pm.ImportProjectZip(ofd.FileName);
                RefreshProjects(p.id);
                ShowToast(p.appName);
            }
            catch (Exception ex) { ShowToast("Error: " + ex.Message); }
        }

        private void DeleteCurrentProjectFlow()
        {
            if (_current == null) return;
            if (!Dialogs.ShowConfirm(this, Lang.T("DeleteProject"), string.Format(Lang.T("ConfirmDelete"), _current.appName), _settings.theme != "light"))
                return;
            _pm.DeleteProject(_current.id);
            _current = null;
            RefreshProjects(null);
        }

        private void ChangeLanguage(string lang)
        {
            _settings.lang = lang;
            Lang.Current = lang;
            TelemetryClient.SetLang(lang);
            _pm.SaveSettings(_settings);
            ApplyLocalizedTexts();
            RenderProjectList();
            PopulateConfigTab();
            PopulateBuildTab();
            UpdateEditorStats();
        }

        private void ChangeTheme(string theme)
        {
            _settings.theme = theme;
            _pm.SaveSettings(_settings);
            ApplyThemeBrushes(theme != "light");
            ApplyLocalizedTexts();
            RenderProjectList();
        }

        private void CheckUpdatesAsync()
        {
            _lblUpdateInfo.Text = "...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers["User-Agent"] = "ApkForge/" + VersionInfo.Current;
                        string json = wc.DownloadString("https://master202p-dev.github.io/ApkForge/manifest.json");
                        JavaScriptSerializer jss = new JavaScriptSerializer();
                        Dictionary<string, object> obj = jss.Deserialize<Dictionary<string, object>>(json);
                        string remoteVer = obj != null && obj.ContainsKey("version") ? Convert.ToString(obj["version"]) : VersionInfo.Current;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (string.Equals(remoteVer, VersionInfo.Current, StringComparison.OrdinalIgnoreCase))
                            {
                                _lblUpdateInfo.Text = string.Format(Lang.T("UpToDate"), VersionInfo.Current);
                            }
                            else
                            {
                                _lblUpdateInfo.Text = string.Format(Lang.T("UpdateAvailable"), remoteVer);
                                if (Dialogs.ShowConfirm(this, Lang.T("CheckUpdates"), _lblUpdateInfo.Text, _settings.theme != "light"))
                                {
                                    try { Process.Start("https://master202p-dev.github.io/ApkForge/"); } catch { }
                                }
                            }
                        }));
                    }
                }
                catch
                {
                    Dispatcher.BeginInvoke(new Action(delegate { _lblUpdateInfo.Text = Lang.T("UpdateCheckErr"); }));
                }
            });
        }

        private void ApplyLocalizedTexts()
        {
            Title = Lang.T("AppTitle");
            _btnNewProject.Content = Lang.T("NewProject");
            if (_lblSearchPlaceholder != null) _lblSearchPlaceholder.Text = Lang.T("SearchProjects");
            _btnImportZipPrj.Content = Lang.T("ImportArchive");
            _lblUnlimited.Text = Lang.T("UnlimitedBadge");
            _btnSettingsNav.Content = "⚙  " + Lang.T("Settings");

            _tabCode.Content = Lang.T("TabCode");
            _tabConfig.Content = Lang.T("TabConfig");
            _tabBuild.Content = Lang.T("TabBuild");
            _tabPreview.Content = Lang.T("TabPreview");

            _btnModeLocal.Content = Lang.T("ModeLocal");
            _btnModeUrl.Content = Lang.T("ModeUrl");
            _btnAddFile.Content = Lang.T("AddFile");
            _btnImpFile.Content = Lang.T("ImportFile");
            _btnImpFolder.Content = Lang.T("ImportFolder");
            _btnImpZip.Content = Lang.T("ImportZip");
            _btnDelFile.Content = Lang.T("DeleteFile");
            _btnSaveCode.Content = Lang.T("SaveCode");

            _btnAutoPkg.Content = Lang.T("AutoPkg");
            _btnUploadIcon.Content = Lang.T("UploadIcon");
            _btnGenIcon.Content = Lang.T("GenerateIcon");
            _btnSaveConfig.Content = Lang.T("SaveConfig");

            _btnBumpMinor.Content = Lang.T("BumpMinor");
            _btnBumpMajor.Content = Lang.T("BumpMajor");
            _btnBumpAndBuild.Content = Lang.T("BumpAndRebuild");
            _btnBuildApk.Content = string.Format(Lang.T("BuildApkNow"), _current != null ? _current.versionName : "1.0");

            _btnPrevRefresh.Content = Lang.T("RefreshPreview");
            _btnPrevRotate.Content = Lang.T("RotatePreview");
            _btnPrevBrowser.Content = Lang.T("OpenInBrowser");

            _btnThemeDark.Content = Lang.T("ThemeDark");
            _btnThemeLight.Content = Lang.T("ThemeLight");
            _btnOpenProjectsDir.Content = Lang.T("OpenProjectsFolder");
            _btnExportZip.Content = Lang.T("ExportProjectZip");
            _btnDupPrj.Content = Lang.T("DuplicateProject");
            _btnDelPrj.Content = Lang.T("DeleteProject");
            _btnCheckUpdates.Content = Lang.T("CheckUpdates");
            if (_btnTelemetryPreview != null) _btnTelemetryPreview.Content = Lang.T("TelemetryWhatSent");

            HighlightTab(_btnLangRu, _settings.lang == "ru");
            HighlightTab(_btnLangEn, _settings.lang == "en");
            HighlightTab(_btnThemeDark, _settings.theme != "light");
            HighlightTab(_btnThemeLight, _settings.theme == "light");

            UpdateTaggedTexts(_rootBorder);
        }

        private void UpdateTaggedTexts(DependencyObject root)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                TextBlock tb = child as TextBlock;
                if (tb != null && tb.Tag is string) tb.Text = Lang.T((string)tb.Tag);
                CheckBox cb = child as CheckBox;
                if (cb != null && cb.Tag is string) cb.Content = Lang.T((string)cb.Tag);
                UpdateTaggedTexts(child);
            }
        }

        private void RefreshIconPreview()
        {
            if (_current == null) return;
            _imgConfigIcon.Source = LoadImageNoLock(_pm.GetIconPath(_current.id));
        }

        private static BitmapImage LoadImageNoLock(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bi.UriSource = new Uri(path);
                bi.EndInit();
                bi.Freeze();
                return bi;
            }
            catch { return null; }
        }

        private void ToggleMaximize()
        {
            if (_isMaximizedCustom)
            {
                Left = _restoreBounds.Left;
                Top = _restoreBounds.Top;
                Width = _restoreBounds.Width;
                Height = _restoreBounds.Height;
                _rootBorder.CornerRadius = new CornerRadius(14);
                _isMaximizedCustom = false;
            }
            else
            {
                _restoreBounds = new Rect(Left, Top, Width, Height);
                Rect wa = Win32Helper.GetCurrentMonitorWorkArea(this);
                Left = wa.Left;
                Top = wa.Top;
                Width = wa.Width;
                Height = wa.Height;
                _rootBorder.CornerRadius = new CornerRadius(0);
                _isMaximizedCustom = true;
            }
        }

        private void ShowToast(string message)
        {
            _toastText.Text = message;
            _toastBorder.BeginAnimation(OpacityProperty, null);
            DoubleAnimation fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(FunnelWindowAnimator.Dur(160)));
            fadeIn.Completed += delegate
            {
                DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(FunnelWindowAnimator.Dur(260)))
                {
                    BeginTime = TimeSpan.FromMilliseconds(1900)
                };
                _toastBorder.BeginAnimation(OpacityProperty, fadeOut);
            };
            _toastBorder.BeginAnimation(OpacityProperty, fadeIn);
        }

        private void AttachSpotlightOnLoad(Button b)
        {
            b.Loaded += delegate
            {
                Border spot = b.Template != null ? (b.Template.FindName("spot", b) as Border) : null;
                if (spot != null && spot.Tag == null)
                {
                    spot.Tag = true;
                    FunnelWindowAnimator.AttachPointerSpotlight(spot, b, 0.72);
                }
            };
        }

        // --- UI FACTORY HELPERS ---

        private Border MakeCard(Thickness margin)
        {
            Border b = new Border
            {
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(15),
                Margin = margin,
                BorderThickness = new Thickness(1)
            };
            b.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            return b;
        }

        private TextBlock MakeSectionHeader(string langKey)
        {
            TextBlock tb = new TextBlock
            {
                Text = Lang.T(langKey),
                Tag = langKey,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
            return tb;
        }

        private TextBlock MakeMutedLabel(string langKey)
        {
            TextBlock tb = new TextBlock
            {
                Text = Lang.T(langKey),
                Tag = langKey,
                FontSize = 11.8,
                Margin = new Thickness(0, 0, 0, 4)
            };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
            return tb;
        }

        private TextBox MakeInputBox(string text)
        {
            TextBox tb = new TextBox
            {
                Text = text,
                Height = 34,
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 13,
                VerticalContentAlignment = VerticalAlignment.Center,
                BorderThickness = new Thickness(1)
            };
            tb.SetResourceReference(TextBox.BackgroundProperty, "CodeBgBrush");
            tb.SetResourceReference(TextBox.ForegroundProperty, "TextBrush");
            tb.SetResourceReference(TextBox.BorderBrushProperty, "BorderBrush");
            tb.CaretBrush = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            return tb;
        }

        private CheckBox MakeCheckBox(string langKey)
        {
            CheckBox cb = new CheckBox
            {
                Content = Lang.T(langKey),
                Tag = langKey,
                Margin = new Thickness(0, 4, 0, 4),
                FontSize = 12.8
            };
            cb.SetResourceReference(CheckBox.ForegroundProperty, "TextBrush");
            return cb;
        }

        private Button MakeSmallBtn(Action onClick)
        {
            Button b = new Button
            {
                Style = (Style)Resources["AliveBtn"],
                Height = 30,
                FontSize = 11.8,
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(0, 4, 4, 0)
            };
            b.Click += delegate { onClick(); };
            return b;
        }

        private static string FormatBytes(long b)
        {
            if (b < 1024) return b + " B";
            if (b < 1048576) return (b / 1024.0).ToString("0.0") + " KB";
            return (b / 1048576.0).ToString("0.00") + " MB";
        }

        public void RenderWindowScreenshot(string outPngPath)
        {
            Opacity = 1;
            UpdateLayout();
            int w = Math.Max(1, (int)Math.Round(_rootBorder.ActualWidth));
            int h = Math.Max(1, (int)Math.Round(_rootBorder.ActualHeight));
            RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(_rootBorder);
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outPngPath));
            using (FileStream fs = new FileStream(outPngPath, FileMode.Create, FileAccess.Write))
            {
                enc.Save(fs);
            }
        }
    }
}
