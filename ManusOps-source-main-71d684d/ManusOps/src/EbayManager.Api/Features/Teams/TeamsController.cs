using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Teams;

public class TeamDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public int MemberCount { get; set; }
}

public class CreateTeamRequest
{
    public string Name { get; set; } = string.Empty;
}

[ApiController]
[Route("api/teams")]
[Authorize]
public class TeamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CurrentUserService _currentUser;

    public TeamsController(AppDbContext db, CurrentUserService currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TeamDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var teams = await _db.Teams
            .AsNoTracking()
            .VisibleTeams(actor)
            .OrderBy(t => t.Name)
            .Select(t => new TeamDto
            {
                Id = t.Id,
                Name = t.Name,
                IsActive = t.IsActive,
                CreatedAt = t.CreatedAt,
                MemberCount = t.Users.Count
            })
            .ToListAsync(cancellationToken);

        return Ok(teams);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TeamDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        if (!AccessRules.CanAccessTeam(actor, id))
        {
            return NotFound();
        }

        var team = await _db.Teams
            .AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new TeamDto
            {
                Id = t.Id,
                Name = t.Name,
                IsActive = t.IsActive,
                CreatedAt = t.CreatedAt,
                MemberCount = t.Users.Count
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (team is null)
        {
            return NotFound();
        }

        return Ok(team);
    }

    [HttpGet("{id:guid}/pricing")]
    public async Task<ActionResult<TeamPricingDto>> GetPricing(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        if (!await _db.Teams.VisibleTeams(actor).AnyAsync(team => team.Id == id, cancellationToken)) return NotFound();
        var setting = await _db.TeamPricingSettings.AsNoTracking().FirstOrDefaultAsync(x => x.TeamId == id, cancellationToken);
        // GET không tạo cấu hình ngầm: team cũ phải giữ nguyên giá nhập cho tới khi quản trị bấm Lưu.
        return Ok(new TeamPricingDto
        {
            TeamId = id,
            DefaultMarkupPercent = setting?.DefaultMarkupPercent ?? 0m,
            RoundTo = setting?.RoundTo,
            SourceMarkupPercents = setting?.SourceMarkups() ?? [],
            UpdatedAt = setting?.UpdatedAt
        });
    }

    [HttpPut("{id:guid}/pricing")]
    public async Task<ActionResult<TeamPricingDto>> UpdatePricing(Guid id, [FromBody] UpdateTeamPricingRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        if (!await _db.Teams.VisibleTeams(actor).AnyAsync(team => team.Id == id, cancellationToken)) return NotFound();
        if (actor.Role is not (UserRole.SystemAdmin or UserRole.TeamAdmin)) return Forbid();

        var errors = new Dictionary<string, string[]>();
        if (request.DefaultMarkupPercent is < -90m or > 500m)
            errors["defaultMarkupPercent"] = ["Markup phải từ -90% đến 500%."];
        if (request.RoundTo is decimal ending && (ending < 0m || ending > .99m || decimal.Round(ending, 2) != ending))
            errors["roundTo"] = ["Làm tròn phải để trống hoặc từ 0 đến 0,99, tối đa 2 chữ số thập phân."];
        Dictionary<string, decimal>? sourceMarkups = null;
        if (request.SourceMarkupPercents is not null)
        {
            sourceMarkups = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var known = SourceCatalog.DropshipSources.Concat(SourceCatalog.PodSources).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var (rawSource, markup) in request.SourceMarkupPercents)
            {
                // Lưu đúng tên chuẩn của nguồn để import (dùng tên chuẩn) tra được, dù client gửi "walmart".
                var canonical = known.FirstOrDefault(name => string.Equals(name, rawSource?.Trim(), StringComparison.OrdinalIgnoreCase));
                if (canonical is null) errors["sourceMarkupPercents"] = [$"Nguồn \"{rawSource}\" không được hỗ trợ."];
                else if (markup is < -90m or > 500m) errors["sourceMarkupPercents"] = [$"Mức của {canonical} phải từ -90% đến 500%."];
                else sourceMarkups[canonical] = markup;
            }
        }
        if (errors.Count > 0) throw new AppException(400, "Cấu hình giá không hợp lệ.", "validation_error", errors);

        var setting = await _db.TeamPricingSettings.FirstOrDefaultAsync(x => x.TeamId == id, cancellationToken);
        if (setting is null)
        {
            setting = new TeamPricingSetting { TeamId = id };
            _db.TeamPricingSettings.Add(setting);
        }
        setting.DefaultMarkupPercent = request.DefaultMarkupPercent;
        setting.RoundTo = request.RoundTo;
        if (sourceMarkups is not null) setting.SourceMarkupsJson = System.Text.Json.JsonSerializer.Serialize(sourceMarkups);
        setting.UpdatedAt = DateTimeOffset.UtcNow;
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(), ActorUserId = actor.Id, Action = "team.pricing_update",
            EntityType = nameof(TeamPricingSetting), EntityId = id.ToString(), CreatedAt = setting.UpdatedAt,
            MetadataJson = System.Text.Json.JsonSerializer.Serialize(new { setting.DefaultMarkupPercent, setting.RoundTo, SourceMarkupPercents = setting.SourceMarkups() })
        });
        await _db.SaveChangesAsync(cancellationToken);
        return Ok(new TeamPricingDto { TeamId = id, DefaultMarkupPercent = setting.DefaultMarkupPercent, RoundTo = setting.RoundTo, SourceMarkupPercents = setting.SourceMarkups(), UpdatedAt = setting.UpdatedAt });
    }

    [HttpPost]
    [Authorize(Roles = nameof(UserRole.SystemAdmin))]
    public async Task<ActionResult<TeamDto>> Create([FromBody] CreateTeamRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is < 2 or > 200)
        {
            throw new AppException(400, "Tên team phải từ 2 đến 200 ký tự.", "validation_error",
                new Dictionary<string, string[]> { ["name"] = ["Tên team phải từ 2 đến 200 ký tự."] });
        }

        var exists = await _db.Teams.AnyAsync(t => t.Name == name, cancellationToken);
        if (exists)
        {
            throw new AppException(409, "Tên team đã tồn tại.", "duplicate_team",
                new Dictionary<string, string[]> { ["name"] = ["Tên team đã tồn tại."] });
        }

        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var team = new Team
        {
            Id = Guid.NewGuid(),
            Name = name,
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow
        };
        _db.Teams.Add(team);
        _db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorUserId = actor.Id,
            Action = "team.create",
            EntityType = nameof(Team),
            EntityId = team.Id.ToString(),
            CreatedAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(Get), new { id = team.Id }, new TeamDto
        {
            Id = team.Id,
            Name = team.Name,
            IsActive = team.IsActive,
            CreatedAt = team.CreatedAt,
            MemberCount = 0
        });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = nameof(UserRole.SystemAdmin))]
    public async Task<ActionResult<TeamDto>> Update(Guid id, [FromBody] UpdateTeamRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var team = await _db.Teams.Include(t => t.Users).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (team is null)
        {
            return NotFound();
        }

        var changes = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(request.Name) && request.Name.Trim() != team.Name)
        {
            var name = request.Name.Trim();
            if (name.Length is < 2 or > 200)
            {
                throw new AppException(400, "Tên team phải từ 2 đến 200 ký tự.", "validation_error",
                    new Dictionary<string, string[]> { ["name"] = ["Tên team phải từ 2 đến 200 ký tự."] });
            }

            var exists = await _db.Teams.AnyAsync(t => t.Name == name && t.Id != id, cancellationToken);
            if (exists)
            {
                throw new AppException(409, "Tên team đã tồn tại.", "duplicate_team",
                    new Dictionary<string, string[]> { ["name"] = ["Tên team đã tồn tại."] });
            }

            changes["name"] = new { from = team.Name, to = name };
            team.Name = name;
        }

        if (request.IsActive is bool isActive && isActive != team.IsActive)
        {
            changes["isActive"] = new { from = team.IsActive, to = isActive };
            team.IsActive = isActive;
        }

        if (changes.Count > 0)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = actor.Id,
                Action = "team.update",
                EntityType = nameof(Team),
                EntityId = team.Id.ToString(),
                MetadataJson = System.Text.Json.JsonSerializer.Serialize(changes),
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(cancellationToken);
        }

        return Ok(new TeamDto
        {
            Id = team.Id,
            Name = team.Name,
            IsActive = team.IsActive,
            CreatedAt = team.CreatedAt,
            MemberCount = team.Users.Count
        });
    }
}

public class UpdateTeamRequest
{
    public string? Name { get; set; }
    public bool? IsActive { get; set; }
}
