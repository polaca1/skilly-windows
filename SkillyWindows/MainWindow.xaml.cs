namespace SkillyWindows;
public partial class MainWindow : System.Windows.Window {
 public MainWindow(){InitializeComponent();Width=Math.Min(1180,System.Windows.SystemParameters.WorkArea.Width-40);Height=Math.Min(870,System.Windows.SystemParameters.WorkArea.Height-40);}
}
