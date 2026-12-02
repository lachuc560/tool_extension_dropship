using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Hubs;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Tasks;

public class WorkTaskDto
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public string? TeamName { get; set; }
    public string Type { get; set; } = nameof(WorkTaskType.Manual);
    public string Department { get; set; } = nameof(WorkTaskDepartment.General);
    public string Priority { get; set; } = nameof(WorkTaskPriority.Normal);
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LinkedEntityType { get; set; }
    public Guid? LinkedEntityId { get; set; }
    public string? LinkedEntityReference { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public Guid? AssigneeUserId { get; set; }
    public string? AssigneeName { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public string Status { get; set; } = nameof(WorkTaskStatus.Open);
    public string? ResultNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}

public class CreateWorkTaskRequest
{
    public Guid? TeamId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Type { get; set; }
    public string? Department { get; set; }
    public string? Priority { get; set; }
    public string? LinkedEntityType { get; set; }
    public Guid? LinkedEntityId { get; set; }
    public string? LinkedEntityReference { get; set; }
    public Guid? AssigneeUserId { get; set; }
    public DateTimeOffset? Deadline { get; set; }
}

public class UpdateWorkTaskRequest
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public string? Department { get; set; }
    public string? Priority { get; set; }
    public string? Status { get; set; }
    public Guid? AssigneeUserId { get; set; }
    public bool ClearAssignee { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public bool ClearDeadline { get; set; }
    public string? ResultNote { get; set; }
}

public class WorkTaskService
{
    private readonly AppDbContext _db;
    private readonly IRealtimeNotifier _realtime;

    public WorkTaskService(AppDbContext db, IRealtimeNotifier realtime)
    {
        _db = db;
        _realtime = realtime;
    }

    public async Task<IReadOnlyList<WorkTaskDto>> ListAsync(
        User actor,
        bool mine,
        string? status,
        string? scope,
        string? department,
        CancellationToken cancellationToken)
    {
        var query = Visible(actor)
            .Include(t => t.Team)
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .AsNoTracking();
        var normalizedScope = mine ? "mine" : scope?.Trim().ToLowerInvariant();
        if (normalizedScope == "mine")
        {
            query = query.Where(t => t.AssigneeUserId == actor.Id);
        }
        else if (normalizedScope == "created")
        {
            query = query.Where(t => t.CreatedByUserId == actor.Id);
        }
        else if (normalizedScope == "unassigned")
        {
            query = query.Where(t => t.AssigneeUserId == null);
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<WorkTaskStatus>(status, true, out var parsed))
        {
            query = query.Where(t => t.Status == parsed);
        }

        if (!string.IsNullOrWhiteSpace(department) &&
            Enum.TryParse<WorkTaskDepartment>(department, true, out var parsedDepartment))
        {
            query = query.Where(t => t.Department == parsedDepartment);
        }

        var rows = await query
            .OrderBy(t => t.Status == WorkTaskStatus.Done || t.Status == WorkTaskStatus.Cancelled)
            .ThenByDescending(t => t.Priority)
            .ThenBy(t => t.Deadline == null)
            .ThenBy(t => t.Deadline)
            .ThenByDescending(t => t.CreatedAt)
            .Take(300)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<WorkTaskDto> CreateAsync(User actor, CreateWorkTaskRequest request, CancellationToken cancellationToken)
    {
        var teamId = request.TeamId ?? actor.TeamId ?? throw new AppException(400, "Cần team để tạo việc.", "validation_error");
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Không có quyền tạo việc cho team này.", "forbidden");
        }

        if (!await _db.Teams.AsNoTracking().AnyAsync(t => t.Id == teamId && t.IsActive, cancellationToken))
        {
            throw new AppException(400, "Team không tồn tại hoặc đã bị vô hiệu hóa.", "validation_error");
        }

        var title = ValidateText(request.Title, "Tiêu đề việc", 3, 300, "title", required: true)!;
        var description = ValidateText(request.Description, "Nội dung bàn giao", 0, 5_000, "description");
        var reference = ValidateText(request.LinkedEntityReference, "Mã tham chiếu", 0, 240, "linkedEntityReference");

        var type = ParseEnum(request.Type, WorkTaskType.Manual, "Loại công việc", "type");
        if ((type is WorkTaskType.OrderIssue or WorkTaskType.AccountIssue) && string.IsNullOrWhiteSpace(description))
        {
            throw new AppException(400, "Cần mô tả vấn đề để bộ phận nhận có thể xử lý.", "validation_error",
                new Dictionary<string, string[]> { ["description"] = ["Nhập bối cảnh, vấn đề và yêu cầu cần kiểm tra."] });
        }

        var targetDepartment = ParseEnum(request.Department, WorkTaskDepartment.General, "Bộ phận nhận", "department");
        var priority = ParseEnum(request.Priority, WorkTaskPriority.Normal, "Mức ưu tiên", "priority");
        if (type == WorkTaskType.OrderIssue && targetDepartment == WorkTaskDepartment.General)
        {
            targetDepartment = WorkTaskDepartment.Fulfillment;
        }
        else if (type == WorkTaskType.AccountIssue && targetDepartment == WorkTaskDepartment.General)
        {
            targetDepartment = WorkTaskDepartment.Resources;
        }

        var assigneeId = request.AssigneeUserId ?? (actor.Role == UserRole.Employee ? actor.Id : (Guid?)null);
        if (actor.Role == UserRole.Employee && assigneeId != actor.Id)
            throw new AppException(403, "Nhân viên chỉ được nhận việc cho chính mình.", "forbidden");
        await ValidateAssigneeAsync(assigneeId, teamId, cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            Type = type,
            Department = targetDepartment,
            Priority = priority,
            Title = title,
            Description = description,
            LinkedEntityType = ValidateText(request.LinkedEntityType, "Loại dữ liệu liên kết", 0, 48, "linkedEntityType"),
            LinkedEntityId = request.LinkedEntityId,
            LinkedEntityReference = reference,
            CreatedByUserId = actor.Id,
            AssigneeUserId = assigneeId,
            Deadline = request.Deadline,
            Status = WorkTaskStatus.Open,
            CreatedAt = now,
            UpdatedAt = now
        };
        _db.WorkTasks.Add(task);
        _db.AuditLogs.Add(Audit(actor.Id, "task.create", task.Id, new
        {
            title,
            type = type.ToString(),
            department = targetDepartment.ToString(),
            priority = priority.ToString(),
            assignee = assigneeId,
            linkedEntityType = task.LinkedEntityType,
            linkedEntityId = task.LinkedEntityId
        }));
        await _db.SaveChangesAsync(cancellationToken);
        await _realtime.TaskUpdated(teamId, new { task.Id, action = "created" }, cancellationToken);
        var created = await Visible(actor)
            .Include(t => t.Team)
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .AsNoTracking()
            .FirstAsync(t => t.Id == task.Id, cancellationToken);
        return ToDto(created);
    }

    public async Task<WorkTaskDto> UpdateAsync(User actor, Guid id, UpdateWorkTaskRequest request, CancellationToken cancellationToken)
    {
        var task = await Visible(actor)
            .Include(t => t.Team)
            .Include(t => t.CreatedBy)
            .Include(t => t.Assignee)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (task is null)
        {
            throw new AppException(404, "Không tìm thấy việc.", "not_found");
        }

        if (actor.Role == UserRole.Employee && (request.ClearAssignee || (request.AssigneeUserId.HasValue && request.AssigneeUserId != actor.Id)))
            throw new AppException(403, "Chỉ quản trị viên được chuyển việc cho người khác.", "forbidden");
        var changes = new Dictionary<string, object?>();
        if (request.Title is not null)
        {
            var title = ValidateText(request.Title, "Tiêu đề việc", 3, 300, "title", required: true)!;
            if (title != task.Title)
            {
                changes["title"] = new { from = task.Title, to = title };
                task.Title = title;
            }
        }

        if (request.Description is not null)
        {
            var description = ValidateText(request.Description, "Nội dung bàn giao", 0, 5_000, "description");
            if (description != task.Description)
            {
                changes["description"] = new { from = task.Description, to = description };
                task.Description = description;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Department))
        {
            var department = ParseRequiredEnum<WorkTaskDepartment>(request.Department, "Bộ phận nhận", "department");
            if (department != task.Department)
            {
                changes["department"] = new { from = task.Department.ToString(), to = department.ToString() };
                task.Department = department;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Priority))
        {
            var priority = ParseRequiredEnum<WorkTaskPriority>(request.Priority, "Mức ưu tiên", "priority");
            if (priority != task.Priority)
            {
                changes["priority"] = new { from = task.Priority.ToString(), to = priority.ToString() };
                task.Priority = priority;
            }
        }

        if (request.ClearAssignee)
        {
            changes["assignee"] = new { from = task.AssigneeUserId, to = (Guid?)null };
            task.AssigneeUserId = null;
            task.Assignee = null;
        }
        else if (request.AssigneeUserId is Guid assigneeId && assigneeId != task.AssigneeUserId)
        {
            await ValidateAssigneeAsync(assigneeId, task.TeamId, cancellationToken);
            changes["assignee"] = new { from = task.AssigneeUserId, to = assigneeId };
            task.AssigneeUserId = assigneeId;
            task.Assignee = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == assigneeId, cancellationToken);
        }

        if (request.ClearDeadline && task.Deadline is not null)
        {
            changes["deadline"] = new { from = task.Deadline, to = (DateTimeOffset?)null };
            task.Deadline = null;
        }
        else if (request.Deadline is DateTimeOffset deadline && deadline != task.Deadline)
        {
            changes["deadline"] = new { from = task.Deadline, to = deadline };
            task.Deadline = deadline;
        }

        if (request.ResultNote is not null)
        {
            var resultNote = ValidateText(request.ResultNote, "Kết quả xử lý", 0, 5_000, "resultNote");
            if (resultNote != task.ResultNote)
            {
                changes["resultNote"] = new { from = task.ResultNote, to = resultNote };
                task.ResultNote = resultNote;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            var status = ParseRequiredEnum<WorkTaskStatus>(request.Status, "Trạng thái", "status");
            if (status == WorkTaskStatus.Done &&
                (task.Type is WorkTaskType.OrderIssue or WorkTaskType.AccountIssue) &&
                string.IsNullOrWhiteSpace(task.ResultNote))
            {
                throw new AppException(400, "Cần ghi kết quả xử lý trước khi hoàn thành việc.", "validation_error",
                    new Dictionary<string, string[]> { ["resultNote"] = ["Nhập kết quả để Support có thể phản hồi."] });
            }

            if (status != task.Status)
            {
                changes["status"] = new { from = task.Status.ToString(), to = status.ToString() };
                task.Status = status;
                task.CompletedAt = status == WorkTaskStatus.Done ? DateTimeOffset.UtcNow : null;
            }
        }

        if (changes.Count > 0)
        {
            task.UpdatedAt = DateTimeOffset.UtcNow;
            _db.AuditLogs.Add(Audit(actor.Id, "task.update", task.Id, changes));
            await _db.SaveChangesAsync(cancellationToken);
            await _realtime.TaskUpdated(task.TeamId, new { task.Id, action = "updated" }, cancellationToken);
        }

        return ToDto(task);
    }

    private async Task ValidateAssigneeAsync(Guid? assigneeId, Guid teamId, CancellationToken cancellationToken)
    {
        if (assigneeId is not Guid id)
        {
            return;
        }

        var assignee = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.IsActive, cancellationToken);
        if (assignee is null || (assignee.Role != UserRole.SystemAdmin && assignee.TeamId != teamId))
        {
            throw new AppException(400, "Người nhận việc phải là thành viên đang hoạt động của team.", "validation_error",
                new Dictionary<string, string[]> { ["assigneeUserId"] = ["Chọn user cùng team."] });
        }
    }

    private IQueryable<WorkTask> Visible(User actor)
    {
        var query = _db.WorkTasks.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        return actor.TeamId is null ? query.Where(_ => false) : query.Where(t => t.TeamId == actor.TeamId);
    }

    private static WorkTaskDto ToDto(WorkTask task) => new()
    {
        Id = task.Id,
        TeamId = task.TeamId,
        TeamName = task.Team?.Name,
        Type = task.Type.ToString(),
        Department = task.Department.ToString(),
        Priority = task.Priority.ToString(),
        Title = task.Title,
        Description = task.Description,
        LinkedEntityType = task.LinkedEntityType,
        LinkedEntityId = task.LinkedEntityId,
        LinkedEntityReference = task.LinkedEntityReference,
        CreatedByUserId = task.CreatedByUserId,
        CreatedByName = task.CreatedBy?.DisplayName,
        AssigneeUserId = task.AssigneeUserId,
        AssigneeName = task.Assignee?.DisplayName,
        Deadline = task.Deadline,
        Status = task.Status.ToString(),
        ResultNote = task.ResultNote,
        CreatedAt = task.CreatedAt,
        UpdatedAt = task.UpdatedAt,
        CompletedAt = task.CompletedAt
    };

    private static string? ValidateText(string? value, string label, int min, int max, string field, bool required = false)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            if (required)
            {
                throw new AppException(400, $"{label} phải từ {min} ký tự.", "validation_error",
                    new Dictionary<string, string[]> { [field] = [$"Nhập {label.ToLowerInvariant()}."] });
            }

            return null;
        }

        if (trimmed.Length < min || trimmed.Length > max)
        {
            throw new AppException(400, $"{label} phải từ {min} đến {max} ký tự.", "validation_error",
                new Dictionary<string, string[]> { [field] = [$"Độ dài hợp lệ: {min}-{max} ký tự."] });
        }

        return trimmed;
    }

    private static T ParseEnum<T>(string? value, T fallback, string label, string field) where T : struct, Enum
        => string.IsNullOrWhiteSpace(value) ? fallback : ParseRequiredEnum<T>(value, label, field);

    private static T ParseRequiredEnum<T>(string value, string label, string field) where T : struct, Enum
    {
        if (Enum.TryParse<T>(value, true, out var parsed) && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        var choices = string.Join(", ", Enum.GetNames<T>());
        throw new AppException(400, $"{label} không hợp lệ.", "validation_error",
            new Dictionary<string, string[]> { [field] = [$"Chọn một trong: {choices}."] });
    }

    private static AuditLog Audit(Guid actorId, string action, Guid taskId, object metadata) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = nameof(WorkTask),
        EntityId = taskId.ToString(),
        MetadataJson = System.Text.Json.JsonSerializer.Serialize(metadata),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
[Microsoft.AspNetCore.Mvc.Route("api/tasks")]
[Microsoft.AspNetCore.Authorization.Authorize]
public class WorkTasksController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly WorkTaskService _tasks;
    private readonly CurrentUserService _currentUser;

    public WorkTasksController(WorkTaskService tasks, CurrentUserService currentUser)
    {
        _tasks = tasks;
        _currentUser = currentUser;
    }

    [Microsoft.AspNetCore.Mvc.HttpGet]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<WorkTaskDto>>> List(
        [Microsoft.AspNetCore.Mvc.FromQuery] bool mine,
        [Microsoft.AspNetCore.Mvc.FromQuery] string? status,
        [Microsoft.AspNetCore.Mvc.FromQuery] string? scope,
        [Microsoft.AspNetCore.Mvc.FromQuery] string? department,
        CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _tasks.ListAsync(actor, mine, status, scope, department, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<WorkTaskDto>> Create([Microsoft.AspNetCore.Mvc.FromBody] CreateWorkTaskRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _tasks.CreateAsync(actor, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPut("{id:guid}")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<WorkTaskDto>> Update(Guid id, [Microsoft.AspNetCore.Mvc.FromBody] UpdateWorkTaskRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _tasks.UpdateAsync(actor, id, request, cancellationToken));
    }
}
