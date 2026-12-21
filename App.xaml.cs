using System;
using System.Threading.Tasks;
using System.Windows;
using SolidDocRenderer.Views;

namespace SolidDocRenderer;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var splash = new SplashWindow();
        splash.Show();

        var steps = new (int Progress, string Message)[]
        {
            (15, "Đang nạp SolidWorks Geometry Bridge..."),
            (35, "Đang khởi tạo DirectX 11 Rendering Engine..."),
            (60, "Đang tải bộ shader vật liệu & ánh sáng Studio..."),
            (80, "Đang chuẩn bị hệ thống thước đo Documentary HUD..."),
            (100, "Sẵn sàng!")
        };

        foreach (var (progress, message) in steps)
        {
            splash.Dispatcher.Invoke(() =>
            {
                splash.LoadProgress.Value = progress;
                splash.StatusText.Text = message;
            });
            await Task.Delay(550);
        }

        var mainWindow = new MainWindow();
        mainWindow.Show();
        splash.Close();
    }
}