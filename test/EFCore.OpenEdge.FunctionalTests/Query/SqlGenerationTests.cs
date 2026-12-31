using System.Linq;
using EFCore.OpenEdge.FunctionalTests.Shared;
using EFCore.OpenEdge.FunctionalTests.Shared.Models;
using EFCore.OpenEdge.FunctionalTests.TestUtilities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EFCore.OpenEdge.FunctionalTests.Query
{
    public class SqlGenerationTests : ECommerceTestBase
    {
        private const string ORDERED_CUSTOMERS_SQL = """
            SELECT "c"."Id", "c"."Age", "c"."City", "c"."Email", CASE WHEN "c"."IsActive" = 1 THEN 1 ELSE 0 END AS "IsActive", "c"."Name"
            FROM "PUB"."CUSTOMERS_TEST_PROVIDER" AS "c"
            ORDER BY "c"."Id"
            """;

        /// <summary>
        /// Checks the full executed query for each supported combination of Skip and Take.
        /// </summary>
        [Theory]
        [InlineData(5, 10, "OFFSET 5 ROWS FETCH NEXT 10 ROWS ONLY")]
        [InlineData(null, 10, "FETCH FIRST 10 ROWS ONLY")]
        [InlineData(5, null, "OFFSET 5 ROWS")]
        public void PaginationUsesLiteralOffsetAndFetch(int? skip, int? take, string clause)
        {
            SqlCapturingInterceptor interceptor = new SqlCapturingInterceptor();
            using ECommerceTestContext context = this.CreateContextWithSqlCapturing(interceptor);

            IQueryable<Customer> query = context.Customers.OrderBy(customer => customer.Id);
            if (skip.HasValue)
            {
                query = query.Skip(skip.Value);
            }

            if (take.HasValue)
            {
                query = query.Take(take.Value);
            }

            _ = query.ToList();

            string sql = Assert.Single(interceptor.CapturedSql);
            string expected = $"{ORDERED_CUSTOMERS_SQL}\n{clause}";
            Assert.Equal(expected, sql, ignoreLineEndingDifferences: true);
        }

        /// <summary>
        /// Checks that paging values are inlined at both levels of a nested query.
        /// </summary>
        [Fact]
        public void NestedSubqueryWithTakeInlinesBothLimits()
        {
            SqlCapturingInterceptor interceptor = new SqlCapturingInterceptor();
            using ECommerceTestContext context = this.CreateContextWithSqlCapturing(interceptor);

            _ = context.Customers
                .Where(customer => context.Orders
                    .OrderBy(order => order.Id)
                    .Take(2)
                    .Any(order => order.CustomerId == customer.Id))
                .OrderBy(customer => customer.Id)
                .Take(5)
                .ToList();

            string sql = Assert.Single(interceptor.CapturedSql);
            Assert.DoesNotContain("FETCH FIRST ? ROWS", sql);
            Assert.DoesNotContain("FETCH NEXT ? ROWS", sql);
            Assert.Contains("FETCH FIRST 2 ROWS ONLY", sql);
            Assert.Contains("FETCH FIRST 5 ROWS ONLY", sql);
        }

        /// <summary>
        /// Only Count needs a cast because OpenEdge returns a 64-bit aggregate.
        /// </summary>
        [Fact]
        public void CountAndLongCountUseTheirRespectiveResultWidths()
        {
            SqlCapturingInterceptor interceptor = new SqlCapturingInterceptor();
            using ECommerceTestContext context = this.CreateContextWithSqlCapturing(interceptor);

            int count = context.Customers.Count();
            long longCount = context.Customers.LongCount();

            Assert.Equal(count, longCount);
            Assert.Collection(
                interceptor.CapturedSql,
                sql => Assert.Contains("CAST(COUNT(*) AS INT)", sql),
                sql => Assert.StartsWith("SELECT COUNT(*)", sql));
        }

        private ECommerceTestContext CreateContextWithSqlCapturing(SqlCapturingInterceptor interceptor)
        {
            DbContextOptions<ECommerceTestContext> options = base.CreateOptionsBuilder<ECommerceTestContext>()
                .AddInterceptors(interceptor)
                .Options;

            return new ECommerceTestContext(options);
        }
    }
}
