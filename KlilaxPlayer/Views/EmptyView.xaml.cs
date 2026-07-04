using System.Windows.Controls;

namespace KlilaxPlayer.Views;

public partial class EmptyView : UserControl
{
    public EmptyView() { InitializeComponent(); }
    public EmptyView(string title, string subtitle) : this()
    {
        TitleText.Text = title.ToUpperInvariant();
        SubtitleText.Text = subtitle;
    }
}
