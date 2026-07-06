# WPF to Avalonia port conventions (read before porting any XAML)

Target: Avalonia UI 11.1.4, .NET 8. Original WPF source is in `../KlilaxPlayer/`, write the Avalonia versions in `linux/` with the same relative paths but `.axaml` extension for XAML.

## XAML root and namespaces
- WPF `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"` becomes `xmlns="https://github.com/avaloniaui"`.
- Keep `xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`.
- `clr-namespace:` works the same. Drop `xmlns:mc`, `xmlns:d`, `mc:Ignorable`.
- A `UserControl` view: `<UserControl xmlns=... x:Class="KlilaxPlayer.Views.XView"> ... </UserControl>` and code-behind calls `InitializeComponent();` (Avalonia source-generates it).

## Styling model (critical)
- WPF named `<Style x:Key="Foo" TargetType="Button">` becomes an Avalonia `<ControlTheme x:Key="Foo" TargetType="Button">`. It is already ported in `Themes/Controls.axaml`. APPLY it with `Theme="{StaticResource Foo}"` (NOT `Style=`).
- The available ControlTheme keys (same names as WPF): `WindowIconButton`, `WindowCloseButton`, `PillChip` (ToggleButton), `GhostButton`, `NeonPlayButton`, `TransportButton`, `NavItem` (RadioButton), `NeonSlider` (Slider), `NeonSliderV` (vertical Slider), `DarkCombo` (ComboBox), `SearchBox` (TextBox), `Panel` (Border), `TrackRow` (Border), `H1`/`Label`/`Body` (TextBlock). Apply each via `Theme="{StaticResource KEY}"`.
- Resources like brushes/colors are unchanged: `{StaticResource Neon}`, `Bg`, `Card`, `Card2`, `Muted`, `White`, `Hair`, `NeonSoft`, `AppBgBrush`, `UiFont`, `DisplayFont`.

## Property and control differences
- `Visibility="Visible/Collapsed"` becomes `IsVisible="True/False"` (bool). Remove BooleanToVisibility converters, bind IsVisible directly.
- `Effect="{StaticResource NeonGlow}"` (DropShadow): REMOVE it. For a neon glow on a Border use `BoxShadow="0 0 18 0 #66FF1E3C"`. On non-Border elements, just remove the effect.
- Image source `pack://application:,,,/Assets/logo.png` becomes `/Assets/logo.png`.
- `TextTrimming="CharacterEllipsis"` becomes `TextTrimming="CharacterEllipsis"` (Avalonia supports it on TextBlock). `TextWrapping` same.
- Grid: `<Grid.RowDefinitions><RowDefinition Height="Auto"/>...` is identical. `Grid.Row`/`Grid.Column` identical. Column/row shorthand `RowDefinitions="Auto,*"` also works.
- `ContentControl`, `ItemsControl`, `ScrollViewer`, `StackPanel`, `WrapPanel`, `Border`, `Grid`, `TextBlock`, `TextBox`, `Button`, `ToggleButton`, `RadioButton`, `Slider`, `ComboBox`, `Image` all exist in Avalonia.
- `ListBox`/`ListView` exist; prefer `ItemsControl` + `ItemsControl.ItemTemplate` with `<DataTemplate>` (Avalonia DataTemplate uses `x:DataType` for compiled bindings, but classic `{Binding Prop}` still works if you set `AvaloniaUseCompiledBindingsByDefault` off per-binding; simplest: add `x:CompileBindings="False"` on the root of a view that uses runtime bindings).
- Corner radius, Padding, Margin, HorizontalAlignment, VerticalAlignment identical.
- `Cursor="Hand"` becomes `Cursor="Hand"` (Avalonia has `Cursor="Hand"`).

## Events (code-behind)
- WPF `Click="X_Click"` stays `Click="X_Click"`. Handler signature `void X_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)`.
- `MouseLeftButtonDown` becomes `PointerPressed` (args `PointerPressedEventArgs`). `MouseEnter`/`MouseLeave` become `PointerEntered`/`PointerExited`.
- `TextChanged` exists. `SelectionChanged` on ComboBox exists.
- In code-behind, replace `using System.Windows;` and `using System.Windows.Controls;` etc. with `using Avalonia;`, `using Avalonia.Controls;`, `using Avalonia.Interactivity;`, `using Avalonia.Input;`, `using Avalonia.Media;`, `using Avalonia.Threading;`.
- `Dispatcher.Invoke` / `this.Dispatcher.BeginInvoke` becomes `Avalonia.Threading.Dispatcher.UIThread.Post(() => ...)`.
- Find named elements with `this.FindControl<T>("name")` or just reference the generated field `nameField` (Avalonia generates fields for `x:Name`). Prefer the generated field directly.
- `MessageBox` does not exist in Avalonia; replace with a simple no-op or a TODO comment (do not block on dialogs).
- Album art: `Track.Art` now returns `Avalonia.Media.Imaging.Bitmap?`. Bind `Source="{Binding Art}"` on an `Image`, or set `image.Source = track.Art` in code.

## Icons (Segoe MDL2 Assets not on Linux)
Replace every `FontFamily="Segoe MDL2 Assets"` glyph with a plain Unicode symbol and REMOVE the FontFamily (use the default font). Mapping by the glyph currently in the source:
- Play `&#xE768;` -> `▶`   Pause `&#xE769;` -> `⏸`   Prev `&#xE892;` -> `⏮`   Next `&#xE893;` -> `⏭`
- Shuffle `&#xE8B1;` -> `⇄`   Repeat `&#xE8ED;` -> `↻`   Volume `&#xE767;` -> `🔊`   Mute `&#xE74F;` -> `🔇`
- Library `&#xE8F1;` -> `♪`   Moods `&#xE71D;` -> `✦`   Favorites `&#xEB51;` -> `♥`   Recent `&#xE81C;` -> `↺`
- Equalizer `&#xE9E9;` -> `≣`   Recipes `&#xE762;` -> `✎`   Settings `&#xE713;` -> `⚙`
- Mini/Open `&#xE740;` -> `⧉`   Minimize `&#xE921;` -> `▁`   Maximize `&#xE922;` -> `☐`   Close `&#xE8BB;` -> `✕`   Chevron `&#xE70D;` -> `▾`
Keep the same FontSize. If a nav item has both an icon and a text label, keep both.

## Do not
- Do not run any build or dotnet command.
- Do not touch Themes/Controls.axaml unless that is your assigned file.
- Do not add or change business logic in services.
- Report which files you created/changed and any spots you were unsure about.
