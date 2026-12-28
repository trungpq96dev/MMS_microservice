using QRCoder;

namespace MMS.Notification.Features.Labels;

/// <summary>
/// QRCoder, dựng ảnh PNG trong bộ nhớ.
///
/// Mức sửa lỗi Q (khôi phục được ~25%) chứ không phải mức thấp nhất: mã này
/// được in ra giấy và dán lên thùng hàng trong kho, nơi nó sẽ bị xước, bị bụi
/// và bị quét nghiêng.
/// </summary>
public sealed class QrCodeGenerator : IQrCodeGenerator
{
    public byte[] CreatePng(string payload, int pixelsPerModule = 8)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            throw new ArgumentException("QR code payload cannot be empty.", nameof(payload));
        }

        // Giới hạn trên để một tham số truy vấn không ép server dựng ảnh 50 MB.
        var size = Math.Clamp(pixelsPerModule, 2, 20);

        using var generator = new QRCodeGenerator();
        using var data      = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.Q);
        using var png       = new PngByteQRCode(data);

        return png.GetGraphic(size);
    }
}
