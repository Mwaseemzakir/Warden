using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Data.SqlClient;
using Warden.Sample.Data;

namespace Warden.Sample.Security;

/// <summary>
/// WRD5001: SQL for Dapper or ADO.NET built by inserting values into the string (SQL injection).
/// Not run by the demo: there is no SQL Server here. A name such as  x' OR '1'='1  returns every row.
/// </summary>
public static class Wrd5001SqlBuiltFromStrings
{
    private const string OrdersTable = "Orders";

    public enum Status
    {
        Open,
        Closed,
    }

    // ---- Reported ----

    public static IEnumerable<Customer> FindByName(IDbConnection connection, string name) =>
        connection.Query<Customer>($"SELECT * FROM Customers WHERE Name = '{name}'"); // expect: WRD5001

    public static int DeleteByName(IDbConnection connection, string name) =>
        connection.Execute("DELETE FROM Customers WHERE Name = '" + name + "'"); // expect: WRD5001

    public static Task<IEnumerable<Customer>> FindByNameAsync(IDbConnection connection, string name) =>
        connection.QueryAsync<Customer>($"SELECT * FROM Customers WHERE Name = '{name}'"); // expect: WRD5001

    public static Customer? FirstByName(IDbConnection connection, string name) =>
        connection.QueryFirstOrDefault<Customer>(string.Format("SELECT * FROM Customers WHERE Name = '{0}'", name)); // expect: WRD5001

    public static IEnumerable<Customer> FindByEmail(IDbConnection connection, string email) =>
        connection.Query<Customer>(string.Concat("SELECT * FROM Customers WHERE Email = '", email, "'")); // expect: WRD5001

    public static CommandDefinition SearchCommand(string term) =>
        new($"SELECT * FROM Customers WHERE Name LIKE '%{term}%'"); // expect: WRD5001

    public static IEnumerable<Customer> FindBuiltInVariable(IDbConnection connection, string name)
    {
        var sql = $"SELECT * FROM Customers WHERE Name = '{name}'";
        return connection.Query<Customer>(sql); // expect: WRD5001
    }

    public static SqlCommand SqlClientCommand(SqlConnection connection, string name) =>
        new($"SELECT * FROM Customers WHERE Name = '{name}'", connection); // expect: WRD5001

    public static void AdoNetCommandText(DbConnection connection, string name)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Customers WHERE Name = '" + name + "'"; // expect: WRD5001
    }

    // ---- Not reported ----

    public static IEnumerable<Customer> FindByNameSafely(IDbConnection connection, string name) =>
        connection.Query<Customer>("SELECT * FROM Customers WHERE Name = @name", new { name });

    public static void AdoNetParameter(DbConnection connection, string name)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Customers WHERE Name = @name";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@name";
        parameter.Value = name;
        command.Parameters.Add(parameter);
    }

    // Constants and nameof are part of the code, not input.
    public static IEnumerable<Order> FromConstants(IDbConnection connection) =>
        connection.Query<Order>($"SELECT * FROM {OrdersTable} ORDER BY {nameof(Order.CreatedAt)}");

    // Numbers, dates, GUIDs and enums cannot carry SQL.
    public static IEnumerable<Order> FromSafeValues(IDbConnection connection, int id, DateTime since, Guid key, Status status) =>
        connection.Query<Order>($"SELECT * FROM Orders WHERE Id > {id} AND CreatedAt > '{since:O}' AND Ref <> '{key}' AND Status = {(int)status}");

    // Known limitation: SQL built over several statements is not followed.
    public static IEnumerable<Customer> BuiltOverSeveralStatements(IDbConnection connection, string name)
    {
        var sql = "SELECT * FROM Customers";
        sql += $" WHERE Name = '{name}'";
        return connection.Query<Customer>(sql);
    }
}
