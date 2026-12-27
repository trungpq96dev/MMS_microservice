using Microsoft.AspNetCore.Authorization;

namespace MMS.Identity;

public sealed class MasterExcelController(IdentityExcelService excel, IAuthorizationService authorization)
    : MasterExcelControllerBase(excel, authorization);
