using TablesToMeaning.Domain.Ontology;

namespace TablesToMeaning.Domain.Tests;

public sealed class SqlTypeMapperTests
{
    [Theory]
    [InlineData("INTEGER", XsdDatatype.XsdInteger)]
    [InlineData("int", XsdDatatype.XsdInteger)]
    [InlineData("NVARCHAR(40)", XsdDatatype.XsdString)]
    [InlineData("TEXT", XsdDatatype.XsdString)]
    [InlineData("NUMERIC(10,2)", XsdDatatype.XsdDecimal)]
    [InlineData("REAL", XsdDatatype.XsdDouble)]
    [InlineData("DATETIME", XsdDatatype.XsdDateTime)]
    [InlineData("DATE", XsdDatatype.XsdDate)]
    [InlineData("BOOLEAN", XsdDatatype.XsdBoolean)]
    [InlineData("BLOB", XsdDatatype.XsdBase64Binary)]
    [InlineData("", XsdDatatype.XsdBase64Binary)]
    public void Maps_declared_types_using_sqlite_affinity(string declaredType, XsdDatatype expected) =>
        SqlTypeMapper.ToXsd(declaredType).ShouldBe(expected);
}
