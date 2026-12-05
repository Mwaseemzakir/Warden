using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Warden.Sample.Data;

namespace Warden.Sample.Performance;

/// <summary>
/// WRD1002: a LINQ operator on an IQueryable is given a delegate, so C# picks Enumerable's version and the whole
/// table is loaded. The code compiles, runs and returns the right rows, which is why nobody notices.
/// </summary>
public static class Wrd1002DelegateOnQueryable
{
    private static readonly Func<Order, bool> IsOpenFunc = o => o.IsOpen;

    private static readonly Expression<Func<Order, bool>> IsOpenExpression = o => o.IsOpen;

    // ---- Reported ----

    public static List<Order> OpenOrdersByMethod(ShopContext db) =>
        db.Orders.Where(IsOpen).ToList(); // expect: WRD1002

    public static List<Order> OpenOrdersByFunc(ShopContext db) =>
        db.Orders.Where(IsOpenFunc).ToList(); // expect: WRD1002

    public static int CountMatching(ShopContext db, Func<Order, bool> filter) =>
        db.Orders.Count(filter); // expect: WRD1002

    public static List<string> Labels(ShopContext db) =>
        db.Orders.Select(Label).ToList(); // expect: WRD1002

    public static List<Order> OpenOrdersSorted(ShopContext db) =>
        db.Orders.OrderBy(o => o.Id).Where(IsOpen).ToList(); // expect: WRD1002

    // ---- Not reported ----

    public static List<Order> OpenOrdersByLambda(ShopContext db) =>
        db.Orders.Where(o => o.IsOpen).ToList();

    public static List<Order> OpenOrdersByExpression(ShopContext db) =>
        db.Orders.Where(IsOpenExpression).ToList();

    public static IQueryable<Order> Filter(ShopContext db, Expression<Func<Order, bool>> predicate) =>
        db.Orders.Where(predicate);

    public static IEnumerable<Order> OpenInMemory(List<Order> orders) =>
        orders.Where(IsOpen);

    public static IEnumerable<Order> OpenAfterAsEnumerable(ShopContext db) =>
        db.Orders.AsEnumerable().Where(IsOpen);

    // An explicit static call picks Enumerable on purpose.
    public static IEnumerable<Order> OpenOnPurpose(ShopContext db) =>
        Enumerable.Where(db.Orders, IsOpen);

    // Queryable has no ToDictionary, so there is nothing better to bind to.
    public static Dictionary<int, Order> ById(ShopContext db) =>
        db.Orders.ToDictionary(o => o.Id);

    private static bool IsOpen(Order order) => order.IsOpen;

    private static string Label(Order order) => $"#{order.Id}";
}
