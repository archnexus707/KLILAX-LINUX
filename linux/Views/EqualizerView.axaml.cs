using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Styling;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class EqualizerView : UserControl
{
    private readonly Slider[] _bandSliders = new Slider[10];

    public EqualizerView()
    {
        InitializeComponent();
        Loaded += (_, _) => BuildBands();
    }

    private void BuildBands()
    {
        BandsGrid.Children.Clear();
        var chain = ServiceHost.Player.Chain;
        var fx = ServiceHost.Player.Effects;
        for (int i = 0; i < 10; i++)
        {
            int idx = i;
            var slider = new Slider
            {
                Orientation = Orientation.Vertical,
                Minimum = -12,
                Maximum = 12,
                Value = chain?.Eq.BandGains[i] ?? fx.EqBands[i],
                Margin = new Thickness(6, 0, 6, 0),
                MinHeight = 200,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            // Apply the vertical neon slider ControlTheme (Avalonia uses Theme, not Style).
            if (Application.Current is { } app && app.TryFindResource("NeonSliderV", out var theme) && theme is ControlTheme ct)
                slider.Theme = ct;
            slider.ValueChanged += (_, e) =>
            {
                // Live chain (if playing) + persistent settings for the next track
                ServiceHost.Player.Chain?.Eq.SetBand(idx, (float)e.NewValue);
                ServiceHost.Player.Effects.EqBands[idx] = (float)e.NewValue;
            };
            _bandSliders[i] = slider;
            BandsGrid.Children.Add(slider);
        }
    }

    private void Preset_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not string presetName) return;
        // Only one preset checked at a time
        PresetFlat.IsChecked = tb == PresetFlat;
        PresetBass.IsChecked = tb == PresetBass;
        PresetVocal.IsChecked = tb == PresetVocal;
        PresetTreble.IsChecked = tb == PresetTreble;

        if (!Enum.TryParse<EqPreset>(presetName, out var preset)) return;
        var c = ServiceHost.Player.Chain;
        c?.Eq.SetPreset(preset);
        // Reflect new gains in the sliders — their ValueChanged also syncs Effects,
        // so presets work with or without an active chain.
        for (int b = 0; b < _bandSliders.Length; b++)
        {
            float g = c?.Eq.BandGains[b] ?? PresetGain(preset, b);
            _bandSliders[b].Value = g;
        }
    }

    private static float PresetGain(EqPreset preset, int band) => preset switch
    {
        EqPreset.Bass => band < 3 ? 6f : 0f,
        EqPreset.Vocal => band is >= 3 and < 6 ? 6f : 0f,
        EqPreset.Treble => band >= 6 ? 6f : 0f,
        _ => 0f
    };

    private void BassBoost_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        BassBoostValue.Text = $"{(int)e.NewValue} dB";
        ServiceHost.Player.Chain?.Eq.SetBassBoost((float)e.NewValue);
        ServiceHost.Player.Effects.BassBoostDb = (float)e.NewValue;
    }
}
