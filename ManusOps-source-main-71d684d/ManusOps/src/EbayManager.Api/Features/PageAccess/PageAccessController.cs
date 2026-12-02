using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.PageAccess;

public record PageAccessPageDto(string Path, string Label, string Group);
public record PageAccessRuleDto(string Role, string Path, bool Allowed);
public record PageAccessResponse(
    string Role,
    string HomePath,
    IReadOnlyList<PageAccessPageDto> Pages,
    IReadOnlyList<PageAccessRuleDto> Rules,
    IReadOnlyList<PageAccessRuleDto> Defaults);

[ApiController]
[Route("api/page-access")]
[Authorize]
public class PageAccessController(CurrentUserService currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PageAccessResponse>> Get(CancellationToken cancellationToken)
    {
        var actor = await currentUser.GetRequiredAsync(cancellationToken);
        var role = actor.Role.ToString();
        var rules = PageAccessCatalog.Pages.Select(p => new PageAccessRuleDto(role, p.Path, p.Roles.Contains(actor.Role))).ToList();
        var pages = PageAccessCatalog.Pages.Where(p => p.Roles.Contains(actor.Role))
            .Select(p => new PageAccessPageDto(p.Path, p.Label, p.Group)).ToList();
        return Ok(new PageAccessResponse(role, PageAccessCatalog.HomePath(actor.Role), pages, rules, rules));
    }
}
