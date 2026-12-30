using System.Windows;

namespace DeskFlow;

/// <summary>Simple picker dialog used for scene history and the recycle bin.</summary>
public partial class ListDialog : Window
{
    /// <summary>0 = closed, 1 = primary action, 2 = secondary action.</summary>
    public int Action { get; private set; }
    public int SelectedIndex => ItemsList.SelectedIndex;

    public ListDialog(string title, string hint, IReadOnlyList<string> items,
        string primaryText, string? secondaryText = null)
    {
        InitializeComponent();
        TitleText.Text = title;
        HintText.Text = hint;
        PrimaryButton.Content = primaryText;
        if (secondaryText is not null)
        {
            SecondaryButton.Content = secondaryText;
            SecondaryButton.Visibility = Visibility.Visible;
        }
        foreach (var item in items)
            ItemsList.Items.Add(item);
        if (ItemsList.Items.Count > 0)
            ItemsList.SelectedIndex = 0;
        ItemsList.MouseDoubleClick += (_, _) => Primary_Click(this, new RoutedEventArgs());
    }

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedIndex < 0) return;
        Action = 1;
        DialogResult = true;
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedIndex < 0) return;
        Action = 2;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Action = 0;
        DialogResult = false;
    }
}
