using System.Windows;
namespace WwanDesk;
public partial class MainWindow : Window
{
 public MainWindow() => InitializeComponent();
 private void Connect_Click(object sender, RoutedEventArgs e) => MessageBox.Show("设备传输层正在独立实现；当前版本尚未连接调制解调器。","WwanDesk",MessageBoxButton.OK,MessageBoxImage.Information);
 private void Folder_Click(object sender, RoutedEventArgs e) { if(sender is System.Windows.Controls.Button b && b.Content is string s) PageTitle.Text=s; }
 private void Diagnostics_Click(object sender, RoutedEventArgs e) => MessageBox.Show("设备诊断模块将在短信传输层完成后接入。","设备诊断");
 private void Compose_Click(object sender, RoutedEventArgs e) => MessageBox.Show("短信编辑与发送功能正在开发中。","写短信");
}