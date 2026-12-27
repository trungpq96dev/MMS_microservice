using Microsoft.AspNetCore.Authorization;

namespace MMS.MasterData;

public sealed class MasterExcelController(MasterDataExcelService excel, IAuthorizationService authorization)
    : MasterExcelControllerBase(excel, authorization);
