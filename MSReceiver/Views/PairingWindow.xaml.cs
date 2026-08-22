using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using QRCoder;

namespace MSReceiver.Views;

public partial class PairingWindow : Window
{
    public PairingWindow(string deviceId, string pairingPayload, DateTimeOffset expiresAt)
    {
        InitializeComponent();
        DeviceIdText.Text = deviceId;
        ExpiryText.Text = $"Expires at {expiresAt.ToLocalTime():t}";
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(pairingPayload, QRCodeGenerator.ECCLevel.Q);
        var bytes = new PngByteQRCode(data).GetGraphic(12);
        var image = new BitmapImage();
        using var stream = new MemoryStream(bytes);
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        QrImage.Source = image;
    }
}
