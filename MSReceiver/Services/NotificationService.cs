using Forms = System.Windows.Forms;

namespace MSReceiver.Services;

public sealed class NotificationService
{
    private readonly Func<bool> _isEnabled;

    public NotificationService(Func<bool> isEnabled) => _isEnabled = isEnabled;

    public void ShowNewDocument(string fileName)
    {
        if (!_isEnabled()) return;
        var notification = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Visible = true,
            BalloonTipTitle = "New document received",
            BalloonTipText = Path.GetFileName(fileName)
        };
        notification.ShowBalloonTip(3000);
        _ = Task.Delay(3500).ContinueWith(_ => notification.Dispose(), TaskScheduler.Default);
    }
}
