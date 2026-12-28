namespace MMS.Procurement.Common;

/// <summary>Mã lỗi nghiệp vụ của Procurement. Mã chung (NOT_FOUND, FORBIDDEN...) nằm ở ErrorCodes trong BuildingBlocks.</summary>
public static class ProcurementErrors
{
    public const string RequestNotEditable    = "REQUEST_NOT_EDITABLE";
    public const string RequestAlreadyDecided = "REQUEST_ALREADY_DECIDED";
    public const string RequestEmpty          = "REQUEST_EMPTY";
    public const string NotRequestOwner       = "NOT_REQUEST_OWNER";
    public const string DepartmentMismatch    = "DEPARTMENT_MISMATCH";
    public const string PoNotEditable         = "PO_NOT_EDITABLE";
    public const string PoNotCancellable      = "PO_NOT_CANCELLABLE";
    public const string PoNoLines             = "PO_NO_LINES";
    public const string PoDuplicateMaterial   = "PO_DUPLICATE_MATERIAL";
}
