#nullable enable

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;

namespace EntityFrameworkCore.OpenEdge.Query.ExpressionVisitors.Internal
{
    /// <summary>
    /// Inlines the values that OpenEdge requires as literals after EF has processed SQL nullability.
    /// </summary>
    public class OpenEdgeParameterBasedSqlProcessor : RelationalParameterBasedSqlProcessor
    {
        /// <inheritdoc />
        public OpenEdgeParameterBasedSqlProcessor(
            RelationalParameterBasedSqlProcessorDependencies dependencies,
            RelationalParameterBasedSqlProcessorParameters parameters)
            : base(dependencies, parameters)
        {
        }

        /// <inheritdoc />
        public override Expression Process(Expression queryExpression, ParametersCacheDecorator parametersDecorator)
        {
            Expression processed = base.Process(queryExpression, parametersDecorator);
            ParameterInliningVisitor visitor = new ParameterInliningVisitor(
                base.Dependencies.SqlExpressionFactory,
                base.Dependencies.TypeMappingSource,
                parametersDecorator);

            return visitor.Visit(processed);
        }

        private sealed class ParameterInliningVisitor(
            ISqlExpressionFactory sqlExpressionFactory,
            IRelationalTypeMappingSource typeMappingSource,
            ParametersCacheDecorator parameters) : ExpressionVisitor
        {
            protected override Expression VisitExtension(Expression node)
            {
                if (node is ShapedQueryExpression shapedQuery)
                {
                    Expression query = this.Visit(shapedQuery.QueryExpression);
                    return shapedQuery.Update(query, shapedQuery.ShaperExpression);
                }

                // Visit children first so subqueries get their own paging values.
                Expression visited = base.VisitExtension(node);
                return visited switch
                {
                    SelectExpression select => this.InlinePagination(select),
                    SqlBinaryExpression { OperatorType: ExpressionType.Equal or ExpressionType.NotEqual } comparison
                        when comparison.Left.Type == typeof(bool) && comparison.Right.Type == typeof(bool)
                        => this.InlineBooleanComparison(comparison),
                    _ => visited
                };
            }

            private SelectExpression InlinePagination(SelectExpression select)
            {
                SqlExpression? offset = this.InlinePageValue(select.Offset);
                SqlExpression? limit = this.InlinePageValue(select.Limit);
                return select.Update(
                    select.Tables,
                    select.Predicate,
                    select.GroupBy,
                    select.Having,
                    select.Projection,
                    select.Orderings,
                    offset,
                    limit);
            }

            private SqlExpression? InlinePageValue(SqlExpression? expression)
            {
                if (expression is not SqlParameterExpression parameter)
                {
                    return expression;
                }

                object value = this.ReadParameter(parameter) ?? 0;
                return sqlExpressionFactory.Constant(value, parameter.TypeMapping);
            }

            private SqlBinaryExpression InlineBooleanComparison(SqlBinaryExpression comparison)
            {
                SqlExpression left = this.InlineBoolean(comparison.Left);
                SqlExpression right = this.InlineBoolean(comparison.Right);
                return comparison.Update(left, right);
            }

            private SqlExpression InlineBoolean(SqlExpression expression)
            {
                object? value = expression switch
                {
                    SqlParameterExpression parameter => this.ReadParameter(parameter),
                    SqlConstantExpression constant => constant.Value,
                    _ => null
                };

                if (value is not bool boolean)
                {
                    return expression;
                }

                int literal = boolean ? 1 : 0;
                RelationalTypeMapping mapping = typeMappingSource.GetMapping(typeof(int));
                return sqlExpressionFactory.Constant(literal, mapping);
            }

            private object? ReadParameter(SqlParameterExpression parameter)
            {
                // Only SQL that embeds a runtime value must bypass EF's command cache.
                return parameters.GetAndDisableCaching()[parameter.InvariantName];
            }
        }
    }
}
