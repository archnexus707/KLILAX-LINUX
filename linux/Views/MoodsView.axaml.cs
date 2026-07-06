using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class MoodsView : UserControl
{
    public event Action? LibraryClicked;

    public MoodsView()
    {
        InitializeComponent();
        Loaded += (_, _) => WireCards();
    }

    private void LibraryChip_Click(object? sender, RoutedEventArgs e)
    {
        LibraryChip.IsChecked = false;
        LibraryClicked?.Invoke();
    }

    private void WireCards()
    {
        // The mood cards are direct children of the UniformGrid, so we can iterate
        // them directly instead of walking the WPF logical tree.
        var container = MoodsGridHost;
        if (container == null) return;
        foreach (var child in container.Children)
        {
            if (child is Border card && card.Tag is string id)
            {
                card.Cursor = new Cursor(StandardCursorType.Hand);
                card.Tapped += (_, _) => ApplyMood(id);
            }
        }
    }

    private void ApplyMood(string id)
    {
        var lib = ServiceHost.Library.All;
        if (lib.Count == 0)
        {
            // TODO dialog: WPF showed a MessageBox prompting the user to add a music folder.
            return;
        }

        if (id == "default")
        {
            var chain = ServiceHost.Player.Chain;
            if (chain != null) MoodsService.Clear(chain);
            var rng = new Random();
            ServiceHost.Queue.Shuffle = false;
            ServiceHost.Queue.SetQueue(lib);
            var first = ServiceHost.Queue.Current;
            if (first != null) ServiceHost.Player.Play(first);
            return;
        }

        var mood = MoodsService.All.FirstOrDefault(m => m.Id == id);
        if (mood == null) return;

        var queue = MoodsService.BuildQueue(mood, lib);
        if (queue.Count == 0) return;

        ServiceHost.Queue.Shuffle = false;
        ServiceHost.Queue.SetQueue(queue, queue[0]);
        ServiceHost.Player.Play(queue[0]);
        // Apply mood effects on the new chain (after Play created it)
        var appliedChain = ServiceHost.Player.Chain;
        if (appliedChain != null) mood.Apply(appliedChain);
    }
}
