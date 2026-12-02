using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Inbox;

public class MacroDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; }
}

public class SaveMacroRequest
{
    public Guid? TeamId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
}

public class MacroService
{
    private readonly AppDbContext _db;

    public MacroService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<MacroDto>> ListAsync(User actor, CancellationToken cancellationToken)
    {
        var query = _db.Macros.AsNoTracking().AsQueryable();
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(m => m.TeamId == actor.TeamId);
        }

        var rows = await query.OrderBy(m => m.Name).Take(200).ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<MacroDto> CreateAsync(User actor, SaveMacroRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var teamId = request.TeamId ?? actor.TeamId ?? throw new AppException(400, "Cần team để tạo câu trả lời mẫu.", "validation_error");
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Không có quyền tạo mẫu cho team này.", "forbidden");
        }

        var name = request.Name?.Trim() ?? string.Empty;
        var body = request.Body?.Trim() ?? string.Empty;
        if (name.Length < 2 || body.Length < 2)
        {
            throw new AppException(400, "Tên và nội dung mẫu phải từ 2 ký tự.", "validation_error",
                new Dictionary<string, string[]> { ["name"] = ["Nhập tên + nội dung."] });
        }

        var macro = new Macro
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Name = name,
            Body = body,
            CreatedByUserId = actor.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        _db.Macros.Add(macro);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "macro.create",
            EntityType = "Macro",
            EntityId = macro.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(macro);
    }

    public async Task DeleteAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var macro = await _db.Macros.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (macro is null || (actor.Role != UserRole.SystemAdmin && macro.TeamId != actor.TeamId))
        {
            throw new AppException(404, "Không tìm thấy mẫu.", "not_found");
        }

        _db.Macros.Remove(macro);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "macro.delete",
            EntityType = "Macro",
            EntityId = macro.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);
    }

    private static MacroDto ToDto(Macro macro) => new()
    {
        Id = macro.Id,
        TeamId = macro.TeamId,
        Name = macro.Name,
        Body = macro.Body,
        UpdatedAt = macro.UpdatedAt
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
[Microsoft.AspNetCore.Mvc.Route("api/macros")]
[Microsoft.AspNetCore.Authorization.Authorize]
public class MacrosController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly MacroService _macros;
    private readonly CurrentUserService _currentUser;

    public MacrosController(MacroService macros, CurrentUserService currentUser)
    {
        _macros = macros;
        _currentUser = currentUser;
    }

    [Microsoft.AspNetCore.Mvc.HttpGet]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<MacroDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _macros.ListAsync(actor, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<MacroDto>> Create([Microsoft.AspNetCore.Mvc.FromBody] SaveMacroRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _macros.CreateAsync(actor, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpDelete("{id:guid}")]
    public async Task<Microsoft.AspNetCore.Mvc.IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _macros.DeleteAsync(actor, id, cancellationToken);
        return NoContent();
    }
}
