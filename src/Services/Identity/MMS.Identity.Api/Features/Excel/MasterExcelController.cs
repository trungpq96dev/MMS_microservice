using Microsoft.AspNetCore.Authorization;

namespace MMS.Identity.Features.Excel;

public sealed class MasterExcelController(IdentityExcelService excel, IAuthorizationService authorization)
    : MasterExcelControllerBase(excel, authorization);
