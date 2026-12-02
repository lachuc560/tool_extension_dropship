namespace EbayManager.Api.Entities;

public enum WorkTaskType
{
    Manual = 0,
    ProcessOrder = 1,
    ReplyChat = 2,
    FixListing = 3,
    Alert = 4,
    OrderIssue = 5,
    AccountIssue = 6
}

public enum WorkTaskStatus
{
    Open = 0,
    InProgress = 1,
    Waiting = 2,
    Done = 3,
    Cancelled = 4
}

public enum WorkTaskDepartment
{
    General = 0,
    Support = 1,
    Fulfillment = 2,
    Resources = 3
}

public enum WorkTaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}

/// <summary>Việc của tôi — task gán cho nhân viên, tạo tay hoặc từ cảnh báo/SLA.</summary>
public class WorkTask
{
    public Guid Id { get; set; }
    public Guid TeamId { get; set; }
    public Team? Team { get; set; }
    public WorkTaskType Type { get; set; } = WorkTaskType.Manual;
    public WorkTaskDepartment Department { get; set; } = WorkTaskDepartment.General;
    public WorkTaskPriority Priority { get; set; } = WorkTaskPriority.Normal;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LinkedEntityType { get; set; }
    public Guid? LinkedEntityId { get; set; }
    public string? LinkedEntityReference { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public User? CreatedBy { get; set; }
    public Guid? AssigneeUserId { get; set; }
    public User? Assignee { get; set; }
    public DateTimeOffset? Deadline { get; set; }
    public WorkTaskStatus Status { get; set; } = WorkTaskStatus.Open;
    public string? ResultNote { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
}
