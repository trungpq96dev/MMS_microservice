using Microsoft.AspNetCore.Authorization;

namespace MMS.MasterData.Features.Excel;

public sealed class MasterExcelController(MasterDataExcelService excel, IAuthorizationService authorization)
    : MasterExcelControllerBase(excel, authorization);
