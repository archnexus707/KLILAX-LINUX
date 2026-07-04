using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void LibraryChip_Click(object sender, RoutedEventArgs e)
    {
        LibraryChip.IsChecked = false;
        LibraryClicked?.Invoke();
    }

    private void WireCards()
    {
        // Attach click handlers to each mood card by walking the visual tree
        var container = MoodsGridHost;
        if (container == null) return;
        foreach (Border card in FindLogicalChildren<Border>(container))
        {
            if (card.Tag is string id)
            {
                card.Cursor = System.Windows.Input.Cursors.Hand;
                card.MouseLeftButtonUp += (_, _) => ApplyMood(id);
            }
        }
    }

    private static System.Collections.Generic.IEnumerable<T> FindLogicalChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        foreach (var child in System.Windows.LogicalTreeHelper.GetChildren(parent))
        {
            if (child is DependencyObject dep)
            {
                if (dep is T t) yield return t;
                foreach (var c in FindLogicalChildren<T>(dep)) yield return c;
            }
        }
    }

    private void ApplyMood(string id)
    {
        var lib = ServiceHost.Library.All;
        if (lib.Count == 0)
        {
            MessageBox.Show(Window.GetWindow(this),
                "No tracks in your library yet. Add a music folder from Library → +Add folder.",
                "KLILAX", MessageBoxButton.OK, MessageBoxImage.Information);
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
