using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CorelExplorer.UI
{
    public static class ThemeResources
    {
        // Adobe Premiere Dark Pro Palette (tuned for CorelDRAW 2020)
        public static readonly SolidColorBrush BgCanvas = FreezeBrush(26, 26, 29);       // #1A1A1D
        public static readonly SolidColorBrush BgPanel = FreezeBrush(33, 33, 38);        // #212126
        public static readonly SolidColorBrush BgHeader = FreezeBrush(40, 40, 46);       // #28282E
        public static readonly SolidColorBrush BgCard = FreezeBrush(44, 44, 52);         // #2C2C34
        public static readonly SolidColorBrush BgCardHover = FreezeBrush(54, 54, 65);    // #363641
        public static readonly SolidColorBrush BgSelected = FreezeBrush(30, 58, 95);     // #1E3A5F
        public static readonly SolidColorBrush BorderSubtle = FreezeBrush(54, 54, 64);   // #363640
        public static readonly SolidColorBrush BorderStrong = FreezeBrush(74, 74, 88);   // #4A4A58
        public static readonly SolidColorBrush AccentBlue = FreezeBrush(45, 140, 235);   // #2D8CEB
        public static readonly SolidColorBrush AccentBlueHover = FreezeBrush(71, 157, 245);
        public static readonly SolidColorBrush GoldStar = FreezeBrush(245, 185, 66);     // #F5B942
        public static readonly SolidColorBrush SuccessGreen = FreezeBrush(34, 197, 94);  // #22C55E
        public static readonly SolidColorBrush DangerRed = FreezeBrush(239, 68, 68);     // #EF4444
        public static readonly SolidColorBrush PaperLight = FreezeBrush(244, 244, 246);  // #F4F4F6
        public static readonly SolidColorBrush TextPrimary = FreezeBrush(234, 236, 239); // #EAECEF
        public static readonly SolidColorBrush TextSecondary = FreezeBrush(156, 163, 175); // #9CA3AF
        public static readonly SolidColorBrush TextMuted = FreezeBrush(110, 116, 128);   // #6E7480

        private static readonly Dictionary<string, SolidColorBrush> HexCache = new Dictionary<string, SolidColorBrush>(StringComparer.OrdinalIgnoreCase);

        public static readonly DrawingBrush CheckerboardBrush = CreateCheckerboardBrush();
        public static readonly ResourceDictionary DarkResources = CreateDarkResourceDictionary();

        private static SolidColorBrush FreezeBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush BrushFromHex(string hex, SolidColorBrush fallback = null)
        {
            if (string.IsNullOrWhiteSpace(hex))
            {
                return fallback ?? BorderStrong;
            }

            SolidColorBrush cached;
            if (HexCache.TryGetValue(hex, out cached))
            {
                return cached;
            }

            try
            {
                Color c = (Color)ColorConverter.ConvertFromString(hex);
                SolidColorBrush b = new SolidColorBrush(c);
                b.Freeze();
                HexCache[hex] = b;
                return b;
            }
            catch
            {
                return fallback ?? BorderStrong;
            }
        }

        private static DrawingBrush CreateCheckerboardBrush()
        {
            DrawingGroup group = new DrawingGroup();

            GeometryDrawing bg = new GeometryDrawing(
                FreezeBrush(34, 34, 40),
                null,
                new RectangleGeometry(new Rect(0, 0, 14, 14)));
            group.Children.Add(bg);

            GeometryGroup squares = new GeometryGroup();
            squares.Children.Add(new RectangleGeometry(new Rect(0, 0, 7, 7)));
            squares.Children.Add(new RectangleGeometry(new Rect(7, 7, 7, 7)));
            GeometryDrawing fg = new GeometryDrawing(FreezeBrush(43, 43, 51), null, squares);
            group.Children.Add(fg);

            DrawingBrush brush = new DrawingBrush(group);
            brush.TileMode = TileMode.Tile;
            brush.Viewport = new Rect(0, 0, 14, 14);
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Freeze();
            return brush;
        }

        private static ResourceDictionary CreateDarkResourceDictionary()
        {
            const string xaml = @"
<ResourceDictionary xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
                    xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">

    <SolidColorBrush x:Key=""DarkBg"" Color=""#212126""/>
    <SolidColorBrush x:Key=""DarkCard"" Color=""#2C2C34""/>
    <SolidColorBrush x:Key=""DarkBorder"" Color=""#3E3E4A""/>
    <SolidColorBrush x:Key=""DarkHover"" Color=""#363641""/>
    <SolidColorBrush x:Key=""DarkText"" Color=""#EAECEF""/>
    <SolidColorBrush x:Key=""DarkAccent"" Color=""#2D8CEB""/>

    <Style TargetType=""ScrollBar"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""#4D4D5A""/>
        <Setter Property=""Width"" Value=""7""/>
        <Setter Property=""MinWidth"" Value=""7""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ScrollBar"">
                    <Grid x:Name=""Bg"" Background=""Transparent"" SnapsToDevicePixels=""true"">
                        <Track x:Name=""PART_Track"" IsDirectionReversed=""true"">
                            <Track.DecreaseRepeatButton>
                                <RepeatButton Command=""ScrollBar.PageUpCommand"" Opacity=""0"" Focusable=""false""/>
                            </Track.DecreaseRepeatButton>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Border Background=""#4A4A57"" CornerRadius=""3.5"" Margin=""1,2,1,2""/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                            <Track.IncreaseRepeatButton>
                                <RepeatButton Command=""ScrollBar.PageDownCommand"" Opacity=""0"" Focusable=""false""/>
                            </Track.IncreaseRepeatButton>
                        </Track>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""Orientation"" Value=""Horizontal"">
                            <Setter Property=""Width"" Value=""Auto""/>
                            <Setter Property=""MinWidth"" Value=""0""/>
                            <Setter Property=""Height"" Value=""7""/>
                            <Setter Property=""MinHeight"" Value=""7""/>
                            <Setter TargetName=""PART_Track"" Property=""IsDirectionReversed"" Value=""False""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ContextMenu"">
        <Setter Property=""Background"" Value=""#25252C""/>
        <Setter Property=""Foreground"" Value=""#EAECEF""/>
        <Setter Property=""BorderBrush"" Value=""#3E3E4A""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""2,4""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ContextMenu"">
                    <Border Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""4""
                            Padding=""{TemplateBinding Padding}"">
                        <StackPanel IsItemsHost=""True"" KeyboardNavigation.DirectionalNavigation=""Cycle""/>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""MenuItem"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""#EAECEF""/>
        <Setter Property=""Padding"" Value=""10,5""/>
        <Setter Property=""FontSize"" Value=""12""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""MenuItem"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""3"" Margin=""2,1"">
                        <Grid Margin=""{TemplateBinding Padding}"">
                            <ContentPresenter ContentSource=""Header"" VerticalAlignment=""Center""/>
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsHighlighted"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#2D8CEB""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Foreground"" Value=""#6E7480""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""Separator"">
        <Setter Property=""Height"" Value=""1""/>
        <Setter Property=""Margin"" Value=""6,3""/>
        <Setter Property=""Background"" Value=""#3A3A46""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Separator"">
                    <Border Height=""1"" Background=""{TemplateBinding Background}""/>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style TargetType=""ToolTip"">
        <Setter Property=""Background"" Value=""#18181C""/>
        <Setter Property=""Foreground"" Value=""#EAECEF""/>
        <Setter Property=""BorderBrush"" Value=""#454552""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""8,5""/>
        <Setter Property=""FontSize"" Value=""11.5""/>
    </Style>

    <Style x:Key=""DarkComboBoxStyle"" TargetType=""ComboBox"">
        <Setter Property=""Background"" Value=""#2C2C34""/>
        <Setter Property=""Foreground"" Value=""#EAECEF""/>
        <Setter Property=""BorderBrush"" Value=""#3E3E4A""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""6,2""/>
        <Setter Property=""FontSize"" Value=""11""/>
        <Setter Property=""SnapsToDevicePixels"" Value=""True""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""ComboBox"">
                    <Grid>
                        <ToggleButton x:Name=""ToggleButton""
                                      Focusable=""false""
                                      IsChecked=""{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}""
                                      ClickMode=""Press"">
                            <ToggleButton.Template>
                                <ControlTemplate TargetType=""ToggleButton"">
                                    <Border x:Name=""Border"" Background=""#2C2C34"" BorderBrush=""#3E3E4A"" BorderThickness=""1"" CornerRadius=""4"">
                                        <Grid>
                                            <Grid.ColumnDefinitions>
                                                <ColumnDefinition Width=""*""/>
                                                <ColumnDefinition Width=""16""/>
                                            </Grid.ColumnDefinitions>
                                            <Path Grid.Column=""1"" HorizontalAlignment=""Center"" VerticalAlignment=""Center""
                                                  Data=""M 0 0 L 3.5 3.5 L 7 0 Z"" Fill=""#9CA3AF""/>
                                        </Grid>
                                    </Border>
                                    <ControlTemplate.Triggers>
                                        <Trigger Property=""IsMouseOver"" Value=""True"">
                                            <Setter TargetName=""Border"" Property=""Background"" Value=""#363641""/>
                                        </Trigger>
                                    </ControlTemplate.Triggers>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter x:Name=""ContentSite""
                                          IsHitTestVisible=""False""
                                          Content=""{TemplateBinding SelectionBoxItem}""
                                          ContentTemplate=""{TemplateBinding SelectionBoxItemTemplate}""
                                          Margin=""7,2,18,2""
                                          VerticalAlignment=""Center""
                                          HorizontalAlignment=""Left""/>
                        <Popup x:Name=""Popup"" Placement=""Bottom"" IsOpen=""{TemplateBinding IsDropDownOpen}""
                               AllowsTransparency=""True"" Focusable=""False"" PopupAnimation=""Fade"">
                            <Border x:Name=""DropDownBorder"" MinWidth=""{TemplateBinding ActualWidth}"" MaxHeight=""220""
                                    Background=""#25252C"" BorderBrush=""#3E3E4A"" BorderThickness=""1"" CornerRadius=""4"" Margin=""0,2,0,0"">
                                <ScrollViewer>
                                    <StackPanel IsItemsHost=""True""/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
        <Setter Property=""ItemContainerStyle"">
            <Setter.Value>
                <Style TargetType=""ComboBoxItem"">
                    <Setter Property=""Foreground"" Value=""#EAECEF""/>
                    <Setter Property=""Background"" Value=""Transparent""/>
                    <Setter Property=""Padding"" Value=""8,5""/>
                    <Setter Property=""Template"">
                        <Setter.Value>
                            <ControlTemplate TargetType=""ComboBoxItem"">
                                <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" Padding=""{TemplateBinding Padding}"">
                                    <ContentPresenter/>
                                </Border>
                                <ControlTemplate.Triggers>
                                    <Trigger Property=""IsHighlighted"" Value=""True"">
                                        <Setter TargetName=""Bd"" Property=""Background"" Value=""#2D8CEB""/>
                                    </Trigger>
                                </ControlTemplate.Triggers>
                            </ControlTemplate>
                        </Setter.Value>
                    </Setter>
                </Style>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""DarkSliderStyle"" TargetType=""Slider"">
        <Setter Property=""Foreground"" Value=""#2D8CEB""/>
        <Setter Property=""Height"" Value=""18""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Slider"">
                    <Grid VerticalAlignment=""Center"">
                        <Border Height=""3"" CornerRadius=""1.5"" Background=""#3A3A46""/>
                        <Track x:Name=""PART_Track"">
                            <Track.DecreaseRepeatButton>
                                <RepeatButton Command=""Slider.DecreaseLarge"">
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType=""RepeatButton"">
                                            <Border Height=""3"" CornerRadius=""1.5"" Background=""#2D8CEB""/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.DecreaseRepeatButton>
                            <Track.Thumb>
                                <Thumb Width=""10"" Height=""10"">
                                    <Thumb.Template>
                                        <ControlTemplate TargetType=""Thumb"">
                                            <Ellipse Fill=""#EAECEF"" Stroke=""#2D8CEB"" StrokeThickness=""1.5""/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                            <Track.IncreaseRepeatButton>
                                <RepeatButton Command=""Slider.IncreaseLarge"">
                                    <RepeatButton.Template>
                                        <ControlTemplate TargetType=""RepeatButton"">
                                            <Border Height=""3"" Background=""Transparent""/>
                                        </ControlTemplate>
                                    </RepeatButton.Template>
                                </RepeatButton>
                            </Track.IncreaseRepeatButton>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""FlatIconButtonStyle"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""Transparent""/>
        <Setter Property=""Foreground"" Value=""#D1D5DB""/>
        <Setter Property=""BorderBrush"" Value=""Transparent""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""5,3""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""4""
                            Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#33333E""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#3E3E4B""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.38""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""AccentButtonStyle"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""#2D8CEB""/>
        <Setter Property=""Foreground"" Value=""#FFFFFF""/>
        <Setter Property=""BorderThickness"" Value=""0""/>
        <Setter Property=""Padding"" Value=""8,4""/>
        <Setter Property=""FontSize"" Value=""11""/>
        <Setter Property=""FontWeight"" Value=""SemiBold""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd"" Background=""{TemplateBinding Background}"" CornerRadius=""4"" Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#479DF5""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#1F75CC""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>

    <Style x:Key=""SecondaryButtonStyle"" TargetType=""Button"">
        <Setter Property=""Background"" Value=""#2C2C34""/>
        <Setter Property=""Foreground"" Value=""#EAECEF""/>
        <Setter Property=""BorderBrush"" Value=""#3E3E4A""/>
        <Setter Property=""BorderThickness"" Value=""1""/>
        <Setter Property=""Padding"" Value=""7,3.5""/>
        <Setter Property=""FontSize"" Value=""11""/>
        <Setter Property=""Cursor"" Value=""Hand""/>
        <Setter Property=""Template"">
            <Setter.Value>
                <ControlTemplate TargetType=""Button"">
                    <Border x:Name=""Bd""
                            Background=""{TemplateBinding Background}""
                            BorderBrush=""{TemplateBinding BorderBrush}""
                            BorderThickness=""{TemplateBinding BorderThickness}""
                            CornerRadius=""4""
                            Padding=""{TemplateBinding Padding}"">
                        <ContentPresenter HorizontalAlignment=""Center"" VerticalAlignment=""Center""/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property=""IsMouseOver"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#363641""/>
                        </Trigger>
                        <Trigger Property=""IsPressed"" Value=""True"">
                            <Setter TargetName=""Bd"" Property=""Background"" Value=""#40404D""/>
                        </Trigger>
                        <Trigger Property=""IsEnabled"" Value=""False"">
                            <Setter Property=""Opacity"" Value=""0.45""/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";

            return (ResourceDictionary)XamlReader.Parse(xaml);
        }

        public static Path CreateIcon(string pathData, Brush fill, double size = 14)
        {
            Path p = new Path();
            p.Data = Geometry.Parse(pathData);
            p.Fill = fill;
            p.Width = size;
            p.Height = size;
            p.Stretch = Stretch.Uniform;
            p.SnapsToDevicePixels = true;
            return p;
        }

        public const string IconBack = "M15.41,16.58L10.83,12L15.41,7.41L14,6L8,12L14,18L15.41,16.58Z";
        public const string IconForward = "M8.59,16.58L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.58Z";
        public const string IconUp = "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z";
        public const string IconRefresh = "M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z";
        public const string IconStarFilled = "M12,17.27L18.18,21L16.54,13.97L22,9.24L14.81,8.62L12,2L9.19,8.62L2,9.24L7.45,13.97L5.82,21L12,17.27Z";
        public const string IconStarOutline = "M12,15.39L8.24,17.66L9.23,13.38L5.91,10.5L10.29,10.13L12,6.09L13.71,10.13L18.09,10.5L14.77,13.38L15.76,17.66M22,9.24L14.81,8.63L12,2L9.19,8.63L2,9.24L7.45,13.97L5.82,21L12,17.27L18.18,21L16.54,13.97L22,9.24Z";
        public const string IconPlus = "M19,13H13V19H11V13H5V11H11V5H13V11H19V13Z";
        public const string IconClose = "M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z";
        public const string IconSearch = "M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z";
        public const string IconGrid = "M3,11H11V3H3M3,21H11V13H3M13,21H21V13H13M13,3V11H21V3";
        public const string IconList = "M3,4H21V8H3V4M3,10H21V14H3V10M3,16H21V20H3V16Z";
        public const string IconHistory = "M13.5,8H12V13L16.28,15.54L17,14.33L13.5,12.25V8M13,3A9,9 0 0,0 4,12H1L4.96,16.03L9,12H6A7,7 0 0,1 13,5A7,7 0 0,1 20,12A7,7 0 0,1 13,19C11.07,19 9.32,18.21 8.06,16.94L6.64,18.36C8.27,20 10.5,21 13,21A9,9 0 0,0 22,12A9,9 0 0,0 13,3";
        public const string IconSidebar = "M3,3H21V21H3V3M9,5V19H19V5H9M5,5V19H7V5H5Z";
        public const string IconPreview = "M12,9A3,3 0 0,0 9,12A3,3 0 0,0 12,15A3,3 0 0,0 15,12A3,3 0 0,0 12,9M12,17A5,5 0 0,1 7,12A5,5 0 0,1 12,7A5,5 0 0,1 17,12A5,5 0 0,1 12,17M12,4.5C7,4.5 2.73,7.61 1,12C2.73,16.39 7,19.5 12,19.5C17,19.5 21.27,16.39 23,12C21.27,7.61 17,4.5 12,4.5Z";
        public const string IconFolder = "M10,4H4C2.89,4 2,4.89 2,6V18A2,2 0 0,0 4,20H20A2,2 0 0,0 22,18V8C22,6.89 21.1,6 20,6H12L10,4Z";
        public const string IconNetwork = "M4,1H20A1,1 0 0,1 21,2V6A1,1 0 0,1 20,7H4A1,1 0 0,1 3,6V2A1,1 0 0,1 4,1M4,9H20A1,1 0 0,1 21,10V14A1,1 0 0,1 20,15H4A1,1 0 0,1 3,14V10A1,1 0 0,1 4,9M4,17H20A1,1 0 0,1 21,18V22A1,1 0 0,1 20,23H4A1,1 0 0,1 3,22V18A1,1 0 0,1 4,17M9,5H10V3H9V5M9,13H10V11H9V13M9,21H10V19H9V21M5,3V5H7V3H5M5,11V13H7V11H5M5,19V21H7V19H5Z";
        public const string IconDrive = "M6,2H18A2,2 0 0,1 20,4V20A2,2 0 0,1 18,22H6A2,2 0 0,1 4,20V4A2,2 0 0,1 6,2M12,4A6,6 0 0,0 6,10C6,13.31 8.69,16 12,16A6,6 0 0,0 18,10A6,6 0 0,0 12,4M12,12A2,2 0 0,1 10,10A2,2 0 0,1 12,8A2,2 0 0,1 14,10A2,2 0 0,1 12,12M18,18H16V20H18V18Z";
        public const string IconPin = "M16,12V4H17V2H7V4H8V12L6,14V16H11.2V22H12.8V16H18V14L16,12Z";
        public const string IconFile = "M14,2H6A2,2 0 0,0 4,4V20A2,2 0 0,0 6,22H18A2,2 0 0,0 20,20V8L14,2M18,20H6V4H13V9H18V20Z";
        public const string IconChevronDown = "M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z";
        public const string IconChevronRight = "M8.59,16.58L13.17,12L8.59,7.41L10,6L16,12L10,18L8.59,16.58Z";
    }
}
