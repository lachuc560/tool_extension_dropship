using EbayManager.Api.Entities;

namespace EbayManager.Api.Common.Authorization;

public static class AccessRules
{
    public static bool CanAccessTeam(User user, Guid teamId)
    {
        if (user.Role == UserRole.SystemAdmin)
        {
            return true;
        }

        return user.TeamId == teamId;
    }

    public static IQueryable<Team> VisibleTeams(this IQueryable<Team> teams, User user)
    {
        if (user.Role == UserRole.SystemAdmin)
        {
            return teams;
        }

        return user.TeamId is null ? teams.Where(_ => false) : teams.Where(t => t.Id == user.TeamId);
    }

    public static IQueryable<User> VisibleUsers(this IQueryable<User> users, User actor)
    {
        if (actor.Role == UserRole.SystemAdmin)
        {
            return users;
        }

        if (actor.Role == UserRole.Employee) return users.Where(u => u.Id == actor.Id);
        return actor.TeamId is null ? users.Where(_ => false) : users.Where(u => u.TeamId == actor.TeamId);
    }

    public static bool CanAccessEbayAccount(User user, EbayAccount account)
    {
        if (user.Role == UserRole.SystemAdmin)
        {
            return true;
        }

        if (user.Role is UserRole.TeamAdmin or UserRole.Accountant)
        {
            return user.TeamId == account.TeamId;
        }

        return account.TeamId == user.TeamId && account.Assignments.Count == 1
            && account.Assignments.Any(assignment => assignment.UserId == user.Id);
    }

    public static void EnsureCanAssign(User actor, Guid? assigneeId)
    {
        if (actor.Role == UserRole.Employee && assigneeId != actor.Id)
        {
            throw new Common.Errors.AppException(403, "Seller chỉ được nhận việc cho chính mình.", "forbidden");
        }
    }

    /// <summary>Chặn thao tác vận hành (đơn/chat/listing/product) với Kế toán — read-only.</summary>
    public static void EnsureCanOperate(User actor)
    {
        if (actor.Role == UserRole.Accountant)
        {
            throw new Common.Errors.AppException(403, "Vai trò Kế toán chỉ xem — không thao tác vận hành.", "forbidden");
        }
    }

    /// <summary>Tài chính (COGS, settlement): Nhân viên vận hành không truy cập.</summary>
    public static void EnsureFinanceAccess(User actor)
    {
        if (actor.Role == UserRole.Employee)
        {
            throw new Common.Errors.AppException(403, "Vai trò Nhân viên không truy cập tài chính.", "forbidden");
        }
    }
}
