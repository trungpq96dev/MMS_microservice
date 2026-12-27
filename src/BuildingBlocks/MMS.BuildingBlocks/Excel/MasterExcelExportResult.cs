namespace MMS.BuildingBlocks;

public sealed record MasterExcelExportResult(byte[] Content, string FileName, string ContentType)
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
}
