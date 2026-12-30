using System.Windows;

namespace DeskFlow;

public partial class NameDialog : Window
{
    public string SceneName => NameBox.Text.Trim();

    public NameDialog(string suggestedName)
    {
        InitializeComponent();
        NameBox.Text = suggestedName;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    private void DialogDrag_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed
            && e.OriginalSource is not System.Windows.Controls.TextBox
            && e.OriginalSource is not System.Windows.Controls.Button)
        {
            try { DragMove(); }
            catch (InvalidOperationException) { /* mouse already released */ }
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (SceneName.Length == 0)
        {
            System.Windows.MessageBox.Show("场景名字不能为空。", "DeskFlow",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
