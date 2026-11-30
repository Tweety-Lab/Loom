using System.Diagnostics.CodeAnalysis;

namespace Loom.Parser.AST.Rules.Default;

/// <summary>
/// Parses the body of a module.
/// </summary>
[ParserRule]
public class ModuleBlockRule : BlockRule
{
    /// <inheritdoc/>
    public ModuleBlockRule(LoomParser parser) : base(parser) { }

    /// <inheritdoc/>
    protected override bool TryParseMember([NotNullWhen(true)] out ASTNode? node)
    {
        if (TryRunRule<StructDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<ClassDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<InterfaceDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<AttributeDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<ExtensionDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<EnumDeclarationRule, ASTNode>(out node))
            return true;

        if (TryRunRule<MethodDeclarationRule, ASTNode>(out node))
            return true;

        node = null;
        return false;
    }
}
