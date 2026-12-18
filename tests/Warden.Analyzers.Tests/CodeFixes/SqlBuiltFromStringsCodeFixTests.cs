using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpCodeFixVerifier<
    Warden.Security.SqlBuiltFromStringsAnalyzer,
    Warden.Security.SqlBuiltFromStringsCodeFixProvider>;

namespace Warden.Tests.CodeFixes;

public class SqlBuiltFromStringsCodeFixTests
{
    private static string Code(string body) => $$"""
        using System.Collections.Generic;
        using System.Data;
        using Dapper;

        class User { public string Name { get; set; } public string Email { get; set; } }

        class Repository
        {
            const string Table = "Users";

        {{body}}
        }
        """;

    [Fact]
    public async Task Quoted_value_becomes_a_parameter()
    {
        var source = Code("""
                IEnumerable<User> Find(IDbConnection db, string name) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name}'"|});
            """);

        var fixedSource = Code("""
                IEnumerable<User> Find(IDbConnection db, string name) =>
                    db.Query<User>("SELECT * FROM Users WHERE Name = @name", new { name });
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.Dapper);
    }

    [Fact]
    public async Task Property_values_and_constants()
    {
        var source = Code("""
                int Update(IDbConnection db, User user) =>
                    db.Execute({|WRD5001:$"UPDATE {Table} SET Email = '{user.Email}' WHERE Name = '{user.Name}'"|});
            """);

        var fixedSource = Code("""
                int Update(IDbConnection db, User user) =>
                    db.Execute($"UPDATE {Table} SET Email = @Email WHERE Name = @Name", new { user.Email, user.Name });
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.Dapper);
    }

    [Fact]
    public async Task Value_repeated_is_passed_once()
    {
        var source = Code("""
                IEnumerable<User> Find(IDbConnection db, string term) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{term}' OR Email = '{term}'"|});
            """);

        var fixedSource = Code("""
                IEnumerable<User> Find(IDbConnection db, string term) =>
                    db.Query<User>("SELECT * FROM Users WHERE Name = @term OR Email = @term", new { term });
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.Dapper);
    }

    [Fact]
    public async Task Named_argument_after_a_transaction()
    {
        var source = Code("""
                int Delete(IDbConnection db, IDbTransaction tx, string name) =>
                    db.Execute({|WRD5001:$"DELETE FROM Users WHERE Name = '{name}'"|}, transaction: tx);
            """);

        var fixedSource = Code("""
                int Delete(IDbConnection db, IDbTransaction tx, string name) =>
                    db.Execute("DELETE FROM Users WHERE Name = @name", transaction: tx, param: new { name });
            """);

        await Verify.VerifyCodeFixWithStubsAsync(source, fixedSource, Stubs.Dapper);
    }

    [Fact]
    public async Task Like_pattern_gets_no_fix()
    {
        var source = Code("""
                IEnumerable<User> Search(IDbConnection db, string term) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name LIKE '%{term}%'"|});
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.Dapper);
    }

    [Fact]
    public async Task Call_that_already_has_parameters_gets_no_fix()
    {
        var source = Code("""
                IEnumerable<User> Find(IDbConnection db, string name, string email) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name}' AND Email = @email"|}, new { email });
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.Dapper);
    }

    [Fact]
    public async Task Value_that_is_a_method_call_gets_no_fix()
    {
        var source = Code("""
                IEnumerable<User> Find(IDbConnection db, string name) =>
                    db.Query<User>({|WRD5001:$"SELECT * FROM Users WHERE Name = '{name.Trim()}'"|});
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.Dapper);
    }

    [Fact]
    public async Task Concatenation_gets_no_fix()
    {
        var source = Code("""
                int Delete(IDbConnection db, string name) =>
                    db.Execute({|WRD5001:"DELETE FROM Users WHERE Name = '" + name + "'"|});
            """);

        await Verify.VerifyNoCodeFixWithStubsAsync(source, Stubs.Dapper);
    }
}
