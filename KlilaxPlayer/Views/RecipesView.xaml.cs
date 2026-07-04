using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

    private void Refresh() => Dispatcher.Invoke(() =>
    {
        RecipesList.ItemsSource = ServiceHost.Recipes.All();
    });

    private void Recipe_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border { DataContext: VibeRecipe r } && ServiceHost.Player.Chain != null)
        {
            ServiceHost.Recipes.Apply(r, ServiceHost.Player.Chain);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
        {
            ServiceHost.Recipes.Delete(name);
        }
    }
}
