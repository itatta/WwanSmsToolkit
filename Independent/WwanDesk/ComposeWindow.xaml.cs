using System.Windows;
namespace WwanDesk;
public partial class ComposeWindow : Window
{
 public string Recipient => RecipientBox.Text.Trim();
 public string MessageBody => BodyBox.Text;
 public ComposeWindow() => InitializeComponent();
 private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
 private void Send_Click(object sender, RoutedEventArgs e)
 {
  if (string.IsNullOrWhiteSpace(Recipient) || string.IsNullOrWhiteSpace(MessageBody))
  { StatusText.Text = "请填写收件人和短信内容。"; return; }
  DialogResult = true;
 }
}