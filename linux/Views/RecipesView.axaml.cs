using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class RecipesView : UserControl
{
    public RecipesView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Refresh();
            ServiceHost.Recipes.Changed += Refresh;
        };
        Unloaded += (_, _) => ServiceHost.Recipes.Changed -= Refresh;
    }

    private void Refresh() => Dispatcher.UIThread.Post(() =>
    {
        RecipesList.ItemsSource = ServiceHost.Recipes.All();
    });

    private void Recipe_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is Border { DataContext: VibeRecipe r } && ServiceHost.Player.Chain != null)
        {
            ServiceHost.Recipes.Apply(r, ServiceHost.Player.Chain);
        }
    }

    private void Delete_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
        {
            ServiceHost.Recipes.Delete(name);
        }
    }
}
