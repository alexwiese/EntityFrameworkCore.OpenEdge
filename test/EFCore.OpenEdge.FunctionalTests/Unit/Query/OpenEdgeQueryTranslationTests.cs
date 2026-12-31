using System.Data.Common;
using System.Linq;
using EFCore.OpenEdge.FunctionalTests.Shared;
using EFCore.OpenEdge.FunctionalTests.Shared.Models;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EFCore.OpenEdge.FunctionalTests.Unit.Query
{
    /// <summary>
    /// Exercises OpenEdge SQL translation without opening a database connection.
    /// </summary>
    public sealed class OpenEdgeQueryTranslationTests
    {
        /// <summary>
        /// ODBC binds each placeholder in order, even when a value appears twice.
        /// </summary>
        [Fact]
        public void CommandBindsEachParameterOccurrenceInSqlOrder()
        {
            using ECommerceTestContext context = CreateContext();
            int lower = 20;
            int upper = 50;

            using DbCommand command = context.Customers
                .Where(customer => customer.Age > lower && customer.Age < upper && customer.Id != lower)
                .Select(customer => customer.Id)
                .CreateDbCommand();

            int placeholders = command.CommandText.Count(character => character == '?');
            Assert.Equal(3, placeholders);
            Assert.Equal(3, command.Parameters.Count);
            Assert.Equal(lower, command.Parameters[0].Value);
            Assert.Equal(upper, command.Parameters[1].Value);
            Assert.Equal(lower, command.Parameters[2].Value);
        }

        /// <summary>
        /// Inlined pagination values must change even when EF reuses a compiled query.
        /// </summary>
        [Fact]
        public void PaginationUsesCurrentOffsetAndLimitForEachPage()
        {
            using ECommerceTestContext context = CreateContext();
            IOrderedQueryable<Customer> customers = context.Customers.OrderBy(customer => customer.Id);

            string firstPage = customers.Skip(2).Take(5).ToQueryString();
            string secondPage = customers.Skip(7).Take(3).ToQueryString();

            Assert.Contains("OFFSET 2 ROWS FETCH NEXT 5 ROWS ONLY", firstPage);
            Assert.Contains("OFFSET 7 ROWS FETCH NEXT 3 ROWS ONLY", secondPage);
        }

        /// <summary>
        /// OpenEdge compares bit columns with integer literals for captured boolean values.
        /// </summary>
        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        public void BooleanFilterUsesIntegerLiteral(bool isActive, int expectedValue)
        {
            using ECommerceTestContext context = CreateContext();

            string sql = context.Customers
                .Where(customer => customer.IsActive == isActive)
                .Select(customer => customer.Id)
                .ToQueryString();

            Assert.Contains($"\"IsActive\" = {expectedValue}", sql);
        }

        /// <summary>
        /// OpenEdge uses DAYOFMONTH for the day component of a DateOnly column.
        /// </summary>
        [Fact]
        public void OrderDateDayFilterUsesDayOfMonth()
        {
            using ECommerceTestContext context = CreateContext();

            string sql = context.Orders
                .Where(order => order.OrderDate.Value.Day == 15)
                .ToQueryString();

            Assert.Contains("DAYOFMONTH(", sql);
        }

        private static ECommerceTestContext CreateContext()
        {
            DbContextOptions<ECommerceTestContext> options = new DbContextOptionsBuilder<ECommerceTestContext>()
                .UseOpenEdge("DSN=TranslationTests", "PUB")
                .Options;

            return new ECommerceTestContext(options);
        }
    }
}
