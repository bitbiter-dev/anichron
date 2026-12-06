using System.Linq.Expressions;

namespace Anichron.Core.Data.Repository;

/// <summary>A page of rows in a <see cref="KeysetCursor"/>'s order.</summary>
/// <typeparam name="T">The row.</typeparam>
/// <param name="Items">The page's rows.</param>
/// <param name="Next">The cursor of the next page, or <c>null</c> on the last page.</param>
public sealed record KeysetPage<T>(IReadOnlyList<T> Items, KeysetCursor? Next);

public static class KeysetPage
{
    /// <summary>Reads one row more than the page holds, and points the next page at the page's last row when it came.</summary>
    /// <typeparam name="T">The row.</typeparam>
    /// <param name="size">The most rows on the page.</param>
    /// <param name="read">Reads at most the given count of rows after the previous page.</param>
    /// <param name="cursorOf">The cursor a row ends its page with.</param>
    public static async Task<KeysetPage<T>> ReadAsync<T>(
        int size, Func<int, Task<IReadOnlyList<T>>> read, Func<T, KeysetCursor> cursorOf)
    {
        var rows = await read(size + 1);
        var items = rows.Take(size).ToList();
        return new KeysetPage<T>(items, rows.Count > size ? cursorOf(items[^1]) : null);
    }

    /// <summary>
    /// Applies the after-cursor filter and "newest first, then id descending" order and take to <paramref name="source"/>.
    /// </summary>
    /// <typeparam name="T">The row.</typeparam>
    /// <param name="source">The rows to page.</param>
    /// <param name="after">The last row of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="at">The row's time field, used as the primary sort key.</param>
    /// <param name="id">The row's id field, used as the tiebreaker.</param>
    /// <param name="take">The most rows to include.</param>
    public static IQueryable<T> Page<T>(
        this IQueryable<T> source,
        KeysetCursor? after,
        Expression<Func<T, Instant>> at,
        Expression<Func<T, Guid>> id,
        int take)
        => source.After(after, at, id, Expression.LessThan).OrderByDescending(at).ThenByDescending(id).Take(take);

    /// <summary>
    /// Applies the after-cursor filter and "oldest first, then id ascending" order and take to <paramref name="source"/>.
    /// </summary>
    /// <typeparam name="T">The row.</typeparam>
    /// <param name="source">The rows to page.</param>
    /// <param name="after">The last row of the previous page, or <c>null</c> for the first page.</param>
    /// <param name="at">The row's time field, used as the primary sort key.</param>
    /// <param name="id">The row's id field, used as the tiebreaker.</param>
    /// <param name="take">The most rows to include.</param>
    public static IQueryable<T> PageOldestFirst<T>(
        this IQueryable<T> source,
        KeysetCursor? after,
        Expression<Func<T, Instant>> at,
        Expression<Func<T, Guid>> id,
        int take)
        => source.After(after, at, id, Expression.GreaterThan).OrderBy(at).ThenBy(id).Take(take);

    private static IQueryable<T> After<T>(
        this IQueryable<T> source,
        KeysetCursor? after,
        Expression<Func<T, Instant>> at,
        Expression<Func<T, Guid>> id,
        Func<Expression, Expression, BinaryExpression> beyond)
    {
        if (after is not { } cursor)
            return source;

        Expression<Func<Instant>> atCapture = () => cursor.At;
        Expression<Func<Guid>> idCapture = () => cursor.Id;

        var param = at.Parameters[0];
        var atBody = at.Body;
        var idBody = ParameterReplacer.Replace(id.Body, param);
        var cursorAt = atCapture.Body;
        var cursorId = idCapture.Body;

        var compareMethod = typeof(Guid).GetMethod(nameof(Guid.CompareTo), [typeof(Guid)])!;
        var predicate = Expression.OrElse(
            beyond(atBody, cursorAt),
            Expression.AndAlso(
                Expression.Equal(atBody, cursorAt),
                beyond(Expression.Call(idBody, compareMethod, cursorId), Expression.Constant(0))));
        return source.Where(Expression.Lambda<Func<T, bool>>(predicate, param));
    }

    private sealed class ParameterReplacer(ParameterExpression to) : ExpressionVisitor
    {
        internal static Expression Replace(Expression body, ParameterExpression to)
            => new ParameterReplacer(to).Visit(body);

        protected override Expression VisitParameter(ParameterExpression node) => to;
    }
}
