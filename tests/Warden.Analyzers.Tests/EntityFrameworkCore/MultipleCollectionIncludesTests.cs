using System.Threading.Tasks;
using Xunit;
using Verify = Warden.Tests.Verifiers.CSharpAnalyzerVerifier<Warden.EntityFrameworkCore.MultipleCollectionIncludesAnalyzer>;

namespace Warden.Tests.EntityFrameworkCore;

public class MultipleCollectionIncludesTests
{
    private static string Code(string body) => $$"""
        using System.Collections.Generic;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;

        class Blog
        {
            public int Id { get; set; }
            public List<Post> Posts { get; set; }
            public List<Person> Contributors { get; set; }
            public List<Tag> Tags { get; set; }
            public Person Owner { get; set; }
        }

        class Post { public List<Comment> Comments { get; set; } public bool IsPublished { get; set; } }
        class Comment { }
        class Tag { }
        class Person { public List<Post> Drafts { get; set; } }

        abstract class Shop
        {
            public abstract DbSet<Blog> Blogs { get; }

        {{body}}
        }
        """;

    private static Task VerifyAsync(string body) =>
        Verify.VerifyAnalyzerAsync(Code(body), Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreRelational, Stubs.EntityFrameworkCoreContext);

    // Reported

    [Fact]
    public async Task Two_sibling_collections_are_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).{|WRD1006:Include(b => b.Contributors)|}.ToList();
            """);
    }

    [Fact]
    public async Task Collection_reached_through_ThenInclude_counts()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs
                    .Include(b => b.Owner).ThenInclude(o => o.Drafts)
                    .{|WRD1006:Include(b => b.Tags)|}
                    .ToList();
            """);
    }

    [Fact]
    public async Task Filtered_include_is_a_collection()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs
                    .Include(b => b.Posts.Where(p => p.IsPublished))
                    .{|WRD1006:Include(b => b.Contributors)|}
                    .ToList();
            """);
    }

    [Fact]
    public async Task Three_collections_are_reported_once()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs
                    .Include(b => b.Posts)
                    .{|WRD1006:Include(b => b.Contributors)|}
                    .Include(b => b.Tags)
                    .ToList();
            """);
    }

    [Fact]
    public async Task Query_kept_in_a_variable_is_reported()
    {
        await VerifyAsync("""
                IQueryable<Blog> Query() => Blogs.Include(b => b.Posts).{|WRD1006:Include(b => b.Tags)|}.Where(b => b.Id > 0);
            """);
    }

    // Not reported

    [Fact]
    public async Task One_path_through_ThenInclude_is_not_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).ThenInclude(p => p.Comments).ToList();
            """);
    }

    [Fact]
    public async Task One_collection_and_a_reference_are_not_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).Include(b => b.Owner).ToList();
            """);
    }

    [Fact]
    public async Task AsSplitQuery_before_is_not_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.AsSplitQuery().Include(b => b.Posts).Include(b => b.Contributors).ToList();
            """);
    }

    [Fact]
    public async Task AsSplitQuery_after_is_not_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).Include(b => b.Contributors).AsSplitQuery().ToList();
            """);
    }

    [Fact]
    public async Task AsSingleQuery_is_a_deliberate_choice()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).Include(b => b.Contributors).AsSingleQuery().ToList();
            """);
    }

    [Fact]
    public async Task String_includes_are_not_reported()
    {
        await VerifyAsync("""
                List<Blog> Load() => Blogs.Include("Posts").Include("Contributors").ToList();
            """);
    }

    [Fact]
    public async Task Project_wide_splitting_behavior_turns_the_rule_off()
    {
        var code = Code("""
                List<Blog> Load() => Blogs.Include(b => b.Posts).Include(b => b.Contributors).ToList();

                // options.UseSqlServer(c, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery));
            """);

        await Verify.VerifyAnalyzerAsync(code, Stubs.EntityFrameworkCore, Stubs.EntityFrameworkCoreRelational);
    }
}
