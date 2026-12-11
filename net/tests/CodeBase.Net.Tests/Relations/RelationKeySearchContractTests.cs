using System.Text;
using AwesomeAssertions;
using CodeBase.Net.Cdx;
using Xunit;

namespace CodeBase.Net.Tests.Relations;

/// <summary>
/// The promise a relation's seek relies on: a search compares exactly the bytes it was given, as many as it was given, and no others.
/// </summary>
/// <value>
/// The reference seeks a child with [c]tfile4seek(key, len)[/c], which compares the first [c]len[/c]
/// bytes of each stored key against the key and nothing past them (specs/RELATIONS.md section 3.2). A
/// relation's key may end in the pad byte, be all zero bytes, or be cut in the middle of a value by the
/// match length, so each is stated here.
/// </value>
[Trait("Layer", "Unit")]
public sealed class RelationKeySearchContractTests
{
    private const int KeyLength = 8;

    [Fact]
    public void AKeyEndingInThePadByteComparesItsPadAndNoMore()
    {
        KeySearch search = Search("ab  ", 4, pad: (byte)' ');

        search.Matches(Key("ab  x   ")).Should().BeTrue("only four bytes are compared");
        search.Matches(Key("ab x    ")).Should().BeFalse("the third byte, a pad, is compared");
    }

    [Fact]
    public void AKeyCutInTheMiddleOfAValueIsAPrefix()
    {
        KeySearch search = Search("bet", 3, pad: (byte)' ');

        search.Matches(Key("beta    ")).Should().BeTrue();
        search.Matches(Key("betamax ")).Should().BeTrue();
        search.Matches(Key("bel     ")).Should().BeFalse();
    }

    [Fact]
    public void AnAllZeroKeyMatchesOnlyKeysWhoseFirstBytesAreZero()
    {
        KeySearch search = Search("\0\0\0\0\0\0\0\0", 7, pad: 0);

        search.Matches([0, 0, 0, 0, 0, 0, 0, 0x41]).Should().BeTrue("the eighth byte is not compared");
        search.Matches([0, 0, 0, 0, 0, 0, 1, 0]).Should().BeFalse();
    }

    [Fact]
    public void AWholeKeyComparesEveryByte()
    {
        KeySearch search = Search("beta    ", 8, pad: (byte)' ');

        search.Matches(Key("beta    ")).Should().BeTrue();
        search.Matches(Key("betamax ")).Should().BeFalse();
    }

    private static KeySearch Search(string key, int length, byte pad)
    {
        byte[] buffer = new byte[KeyLength];
        Encoding.Latin1.GetBytes(key).CopyTo(buffer, 0);

        return KeySearch.Into(buffer, length, KeyLength, pad);
    }

    private static byte[] Key(string key) => Encoding.Latin1.GetBytes(key);
}
