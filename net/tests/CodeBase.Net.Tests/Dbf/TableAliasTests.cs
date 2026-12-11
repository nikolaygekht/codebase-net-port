using AwesomeAssertions;
using Xunit;

namespace CodeBase.Net.Tests.Dbf;

/// <summary>
/// What a table is called in an expression: the default derived from the name it was opened by, and
/// which names a caller may give it instead.
/// </summary>
/// <value>
/// The default is the reference's: the name without path or extension, blanks turned into underscores,
/// cut at 32 characters (D4OPEN.C:785-787, d4data.c:127-142, d4data.h:3461). An assigned name must be
/// one the expression scanner can match, which is 1 to 32 letters, digits and underscores (ADR-92).
/// </value>
[Trait("Layer", "Unit")]
public sealed class TableAliasTests
{
    [Theory]
    [InlineData(@"D:\data\CUSTOMER.DBF", "CUSTOMER")]
    [InlineData("orders.dbf", "orders")]
    [InlineData(@"C:\a.b\NOEXT", "NOEXT")]
    [InlineData("/home/u/Mixed.Case.dbf", "Mixed.Case")]
    public void TheDefaultIsTheFileNameWithoutPathOrExtension(string path, string expected) =>
        TableAlias.Default(path).Should().Be(expected);

    [Fact]
    public void BlanksInTheDefaultBecomeUnderscores() =>
        TableAlias.Default(@"D:\data\my old table.dbf").Should().Be("my_old_table");

    [Fact]
    public void TheDefaultIsCutAtThirtyTwoCharacters() =>
        TableAlias.Default(new string('A', 40) + ".DBF").Should().Be(new string('A', 32));

    [Theory]
    [InlineData("E")]
    [InlineData("emp_2")]
    [InlineData("2024ORDERS")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ012345")]
    public void ANameTheScannerCanMatchIsAccepted(string alias) =>
        FluentActions.Invoking(() => TableAlias.Check(alias)).Should().NotThrow();

    [Theory]
    [InlineData("")]
    [InlineData("A B")]
    [InlineData("A-B")]
    [InlineData("A.B")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456")]
    public void ANameTheScannerCouldNeverMatchIsRefused(string alias) =>
        FluentActions.Invoking(() => TableAlias.Check(alias)).Should().Throw<ArgumentException>();
}
