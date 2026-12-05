namespace Warden.Tests;

/// <summary>
/// Minimal copies of library types, with the same namespaces and signatures as the real ones, so the tests
/// do not download Entity Framework Core, Dapper or ASP.NET Core.
/// </summary>
internal static class Stubs
{
    public const string EntityFrameworkCore = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Collections;
            using System.Collections.Generic;
            using System.Linq;
            using System.Linq.Expressions;
            using System.Threading;
            using System.Threading.Tasks;

            public abstract class DbSet<TEntity> : IQueryable<TEntity> where TEntity : class
            {
                public abstract System.Type ElementType { get; }
                public abstract Expression Expression { get; }
                public abstract IQueryProvider Provider { get; }
                public abstract IEnumerator<TEntity> GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
                public virtual TEntity Find(params object[] keyValues) => null;
                public virtual ValueTask<TEntity> FindAsync(params object[] keyValues) => default;
                public virtual void Add(TEntity entity) { }
                public virtual ValueTask<object> AddAsync(TEntity entity) => default;
            }

            public static class EntityFrameworkQueryableExtensions
            {
                public static Task<List<T>> ToListAsync<T>(this IQueryable<T> source, CancellationToken cancellationToken = default) => null;
                public static Task<T> FirstOrDefaultAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Task<bool> AnyAsync<T>(this IQueryable<T> source, Expression<System.Func<T, bool>> predicate, CancellationToken cancellationToken = default) => null;
                public static Task<int> ExecuteDeleteAsync<T>(this IQueryable<T> source, CancellationToken cancellationToken = default) => null;
            }
        }
        """;

    public const string EntityFrameworkCoreRelational = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Linq;

            public static class RelationalQueryableExtensions
            {
                public static IQueryable<T> FromSqlRaw<T>(this DbSet<T> source, string sql, params object[] parameters) where T : class => null;
            }
        }
        """;

    public const string Dapper = """
        namespace Dapper
        {
            using System.Collections.Generic;
            using System.Data;
            using System.Threading.Tasks;

            public static class SqlMapper
            {
                public static IEnumerable<T> Query<T>(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => null;
                public static Task<IEnumerable<T>> QueryAsync<T>(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => null;
                public static int Execute(this IDbConnection cnn, string sql, object param = null, IDbTransaction transaction = null) => 0;
            }

            public readonly struct CommandDefinition
            {
                public CommandDefinition(string commandText, object parameters = null) { }
            }
        }
        """;

    public const string SqlClient = """
        namespace Microsoft.Data.SqlClient
        {
            using System.Data;
            using System.Data.Common;

            public sealed class SqlCommand : DbCommand
            {
                public SqlCommand() { }
                public SqlCommand(string cmdText) { }
                public SqlCommand(string cmdText, SqlConnection connection) { }
                public override string CommandText { get; set; }
                public override int CommandTimeout { get; set; }
                public override CommandType CommandType { get; set; }
                public override bool DesignTimeVisible { get; set; }
                public override UpdateRowSource UpdatedRowSource { get; set; }
                protected override DbConnection DbConnection { get; set; }
                protected override DbParameterCollection DbParameterCollection => null;
                protected override DbTransaction DbTransaction { get; set; }
                public override void Cancel() { }
                public override int ExecuteNonQuery() => 0;
                public override object ExecuteScalar() => null;
                public override void Prepare() { }
                protected override DbParameter CreateDbParameter() => null;
                protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => null;
            }

            public abstract class SqlConnection : DbConnection { }
        }
        """;

    public const string AspNetCoreCors = """
        namespace Microsoft.AspNetCore.Cors.Infrastructure
        {
            using System;

            public class CorsPolicyBuilder
            {
                public CorsPolicyBuilder SetIsOriginAllowed(Func<string, bool> isOriginAllowed) => this;
                public CorsPolicyBuilder AllowCredentials() => this;
                public CorsPolicyBuilder AllowAnyHeader() => this;
                public CorsPolicyBuilder AllowAnyMethod() => this;
                public CorsPolicyBuilder WithOrigins(params string[] origins) => this;
            }

            public class CorsOptions
            {
                public void AddPolicy(string name, Action<CorsPolicyBuilder> configurePolicy) { }
                public void AddDefaultPolicy(Action<CorsPolicyBuilder> configurePolicy) { }
            }
        }
        """;

    public const string IdentityModelTokens = """
        namespace Microsoft.IdentityModel.Tokens
        {
            using System.Collections.Generic;

            public delegate string IssuerValidator(string issuer, object securityToken, TokenValidationParameters validationParameters);
            public delegate bool AudienceValidator(IEnumerable<string> audiences, object securityToken, TokenValidationParameters validationParameters);

            public class TokenValidationParameters
            {
                public bool ValidateIssuer { get; set; } = true;
                public bool ValidateAudience { get; set; } = true;
                public bool ValidateLifetime { get; set; } = true;
                public bool ValidateIssuerSigningKey { get; set; }
                public bool RequireExpirationTime { get; set; } = true;
                public bool RequireSignedTokens { get; set; } = true;
                public string ValidIssuer { get; set; }
                public IssuerValidator IssuerValidator { get; set; }
                public AudienceValidator AudienceValidator { get; set; }
            }

            public abstract class SecurityKey { }

            public class SymmetricSecurityKey : SecurityKey
            {
                public SymmetricSecurityKey(byte[] key) { }
            }
        }
        """;

    public const string EntityFrameworkCoreContext = """
        namespace Microsoft.EntityFrameworkCore
        {
            using System.Threading;
            using System.Threading.Tasks;

            public class DbContext : System.IDisposable
            {
                public virtual void Add(object entity) { }
                public virtual void Dispose() { }
                public virtual int SaveChanges() => 0;
                public virtual int SaveChanges(bool acceptAllChangesOnSuccess) => 0;
                public virtual Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => null;
            }

            public class DbContextOptionsBuilder
            {
                public virtual DbContextOptionsBuilder EnableSensitiveDataLogging(bool sensitiveDataLoggingEnabled = true) => this;
                public virtual DbContextOptionsBuilder EnableDetailedErrors(bool detailedErrorsEnabled = true) => this;
            }
        }
        """;

    public const string AspNetCoreBuilder = """
        namespace Microsoft.AspNetCore.Builder
        {
            public interface IApplicationBuilder { }

            public static class DeveloperExceptionPageExtensions
            {
                public static IApplicationBuilder UseDeveloperExceptionPage(this IApplicationBuilder app) => app;
            }

            public static class ExceptionHandlerExtensions
            {
                public static IApplicationBuilder UseExceptionHandler(this IApplicationBuilder app, string errorHandlingPath) => app;
            }
        }

        namespace Microsoft.Extensions.Hosting
        {
            public interface IHostEnvironment
            {
                string EnvironmentName { get; }
            }

            public static class HostEnvironmentEnvExtensions
            {
                public static bool IsDevelopment(this IHostEnvironment hostEnvironment) => false;
            }
        }
        """;
}
