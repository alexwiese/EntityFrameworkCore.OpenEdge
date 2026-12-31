using System.Text;
using Microsoft.EntityFrameworkCore.Storage;

namespace EntityFrameworkCore.OpenEdge.Storage.Internal
{
    public class OpenEdgeSqlGenerationHelper : RelationalSqlGenerationHelper, IOpenEdgeSqlGenerationHelper
    {
        /// <inheritdoc />
        public OpenEdgeSqlGenerationHelper(RelationalSqlGenerationHelperDependencies dependencies)
            : base(dependencies)
        {
        }

        public override string StatementTerminator { get; } = "";

        // EF needs distinct parameter names even though ODBC binds by position.
        /// <inheritdoc />
        public override string GenerateParameterNamePlaceholder(string name) => "?";

        /// <inheritdoc />
        public override void GenerateParameterNamePlaceholder(StringBuilder builder, string name) => builder.Append('?');

        /// <inheritdoc />
        public override void DelimitIdentifier(StringBuilder builder, string identifier)
        {
            // Row ID cannot be delimited in OpenEdge
            if (identifier == "rowid")
            {
                base.EscapeIdentifier(builder, identifier);
                return;
            }

            base.DelimitIdentifier(builder, identifier);
        }

        /// <inheritdoc />
        public override string DelimitIdentifier(string identifier)
        {
            // Row ID cannot be delimited in OpenEdge
            if (identifier == "rowid")
            {
                return base.EscapeIdentifier(identifier);
            }

            return base.DelimitIdentifier(identifier);
        }
    }
}
