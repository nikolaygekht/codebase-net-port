using CodeBase.Net.Queries;
using System.Text;
using CodeBase.Net.Dbf;
using CodeBase.Net.Expressions;
using CodeBase.Net.IO;

namespace CodeBase.Net;

/// <summary>
/// The entry point: opens tables and owns them until it is closed.
///
/// An engine owns every table it opens, so closing the engine closes them all. A caller that keeps
/// one in a using statement cannot leak a file handle by forgetting a table, and one that wants a
/// table closed sooner can close it directly.
///
/// Tables of one engine may be opened, used and closed on different threads at the same time; the
/// engine keeps its own bookkeeping consistent. A single table is not: no two operations may run on
/// one table at once, and serialising them is the caller's. See ADR-41.
/// </summary>
public sealed class CodeBaseEngine : IDisposable
{
    private readonly DbfOpener opener;
    private readonly CachingSourceFactory sources;
    private readonly List<Table> open = [];

    // Tables of one engine may be opened and closed from different threads at once (ADR-41), so the
    // list and the closed flag are touched only under this.
    private readonly object gate = new();
    private bool closed;

    /// <summary>
    /// Initializes a new engine reading the real filesystem.
    /// </summary>
    public CodeBaseEngine()
        : this(FileSystem.Instance, FileSystem.Instance)
    {
    }

    /// <summary>
    /// Initializes a new engine reading through the given boundaries, for tests.
    /// </summary>
    internal CodeBaseEngine(IRandomAccessSourceFactory factory, ICompanionFileResolver companions)
    {
        sources = new CachingSourceFactory(factory);
        opener = new DbfOpener(sources, companions);
    }

    /// <summary>
    /// Gets or sets the encoding used for tables that name no code page of their own.
    /// </summary>
    /// <value>
    /// Applies to a table whose language-driver byte is absent or names a code page this library
    /// does not know, which are the two cases where the file itself does not say. A table that does
    /// name one is always read with that, whatever this is set to.
    ///
    /// Null, the default, means code page 437, which is how the C library reads an unmarked table.
    /// Setting this to an encoding you already hold also avoids needing an encoding provider
    /// registered for those tables. See ADR-17.
    ///
    /// It also decides how [c]UPPER[/c] and [c]LOWER[/c] change case in those tables. Left null, they
    /// change the ASCII letters only, as the C library does for an unmarked table; set, they change
    /// case by this encoding, since setting it says what those tables hold. See ADR-65.
    /// </value>
    public Encoding? DefaultEncoding { get; set; }

    /// <summary>
    /// Gets or sets the date picture and century policy expressions are read under.
    /// </summary>
    /// <value>
    /// The reference implementation takes both implicitly — the picture from a compile-time switch
    /// and the century from a read of the system clock — so a two-digit year meant one thing in 1999
    /// and another now. This library makes them a choice, and the default infers no century at all,
    /// which means a tag whose expression reads a two-digit year is refused rather than keyed
    /// differently on a different machine. Set this to reproduce a particular build's answers. See
    /// ADR-42.
    ///
    /// Left unset, it reads and writes dates as [c]ExpressionOptions.Invariant[/c] does, but a tag whose
    /// key passes through the date picture -- DTOC or CTOD anywhere in its expression -- is refused,
    /// because the index does not record which picture built its keys and two pictures of one length
    /// key the same date differently. Setting it, even to [c]Invariant[/c], says which picture that was.
    /// The C library reads such a tag under whatever picture it was compiled with (ADR-74).
    /// </value>
    public ExpressionOptions ExpressionOptions { get; set; } = ExpressionOptions.Unchosen;

    /// <summary>
    /// Gets or sets which of a table's tags a query may be answered with.
    /// </summary>
    /// <value>
    /// The default uses the tags the reference implementation would use, except a collated tag, which
    /// keeps a query's records comparable with what that library returns for the same filter. Widening
    /// it adds the integer, currency and datetime tags, which this library keys and seeks as exactly as
    /// any other -- see [clink=CodeBase.Net.Queries.QueryTagScope]QueryTagScope[/clink].
    /// </value>
    public QueryTagScope QueryTagScope { get; set; } = QueryTagScope.Compatible;

    /// <summary>
    /// Gets or sets which files may have their blocks kept in memory between reads.
    /// </summary>
    /// <value>
    /// [c]BlockCacheMode.WhenExclusive[/c] by default, which is the reference's own shipped value and
    /// **caches nothing today**, because this library opens every file shared and cannot yet exclude a
    /// writer. Set it to [c]BlockCacheMode.Always[/c] when you know nothing else is writing the files,
    /// and read what that costs on the mode itself before you do.
    ///
    /// The decision is taken per file when the file is opened, so this affects tables opened
    /// afterwards and not tables already open.
    /// </value>
    public BlockCacheMode BlockCache
    {
        get => sources.Mode;
        set => sources.Mode = value;
    }

    /// <summary>
    /// Gets or sets how many blocks the cache may hold, zero meaning no cache at all.
    /// </summary>
    /// <value>
    /// 2048 by default, which is a megabyte of 512-byte blocks and holds a small table with its index
    /// whole. What the right default is across table sizes is a measurement this library has not taken;
    /// nothing is allocated until a file qualifies for caching, so the value costs nothing until it is
    /// used.
    /// </value>
    public int BlockCacheBlocks
    {
        get => sources.Windows;
        set => sources.Windows = value;
    }

    /// <summary>
    /// Gets the tables this engine currently has open.
    /// </summary>
    /// <value>
    /// A snapshot, taken when the property is read: tables opened or closed afterwards, on this thread
    /// or another, do not appear in it or vanish from it.
    /// </value>
    public IReadOnlyList<Table> OpenTables
    {
        get
        {
            lock (gate)
            {
                return [.. open];
            }
        }
    }

    /// <summary>
    /// Opens a table, and the memo file accompanying it if its header declares one.
    /// </summary>
    /// <param name="path">The table file.</param>
    /// <returns>The open table, which this engine also owns.</returns>
    /// <exception cref="CodeBaseException">
    /// The file contradicts itself or its own length, names a field type this library cannot read,
    /// declares a memo file that is not beside it, or holds data compressed by CodeBase, which this
    /// library does not support. That is CodeBase's whole-table compression, a version 0x31 table
    /// whose records are stored in compressed blocks (ADR-56); compressed memo entries in an ordinary
    /// table are read and decompressed (ADR-55).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The engine has been closed.</exception>
    public Table OpenTable(string path)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closed), this);

        // Opened outside the lock: reading a header is file I/O, and one slow open must not hold up
        // every other thread's open and close.
        Table table = new(path, opener.Open(path), DefaultEncoding, ExpressionOptions, QueryTagScope, this, Forget);

        lock (gate)
        {
            if (!closed)
            {
                open.Add(table);
                return table;
            }
        }

        // The engine was closed while this table was being opened. Its Dispose has already taken its
        // list, so this table would never be closed by it; close it here and refuse.
        table.Dispose();
        throw new ObjectDisposedException(GetType().FullName);
    }

    /// <summary>
    /// Forgets every block this engine has cached, for every table it has open.
    /// </summary>
    /// <returns>How many blocks were given up.</returns>
    /// <exception cref="ObjectDisposedException">The engine has been closed.</exception>
    /// <value>
    /// [c]code4optSuspend[/c]. What makes [c]BlockCacheMode.Always[/c] a door rather than a one-way
    /// door: a reader who knows the files may have changed under it discards what the cache believes
    /// and reads them again. It costs the next read of each block, and nothing else.
    ///
    /// This is not a substitute for locking. It says "forget what you saw", not "you are now current":
    /// another process can write between this call and the next read, and until locking exists there is
    /// nothing that can promise otherwise.
    /// </value>
    public int DropCachedBlocks()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref closed), this);

        return sources.InvalidateAll();
    }

    /// <summary>
    /// Closes the engine and every table it still has open.
    /// </summary>
    public void Dispose()
    {
        Table[] closing;

        lock (gate)
        {
            if (closed)
                return;

            closed = true;
            closing = [.. open];
            open.Clear();
        }

        // Outside the lock: closing a table calls back into Forget, and a table's close is file I/O.
        foreach (Table table in closing)
            table.Dispose();
    }

    /// <summary>
    /// Stops tracking a table that has closed itself.
    /// </summary>
    /// <summary>
    /// Gives a table a new alias, unless another table this engine has open already answers to it.
    /// </summary>
    /// <param name="table">The table being renamed.</param>
    /// <param name="alias">The new alias, already checked as a name.</param>
    /// <exception cref="ArgumentException">Another open table of this engine has the alias, in any case.</exception>
    /// <value>
    /// The check and the assignment happen under the engine's lock, so two tables renamed at once on
    /// two threads cannot both take one name.
    /// </value>
    internal void Rename(Table table, string alias)
    {
        lock (gate)
        {
            foreach (Table other in open)
            {
                if (!ReferenceEquals(other, table) && string.Equals(other.Alias, alias, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException(
                        $"Another open table, '{other.Path}', already answers to the alias '{alias}'.",
                        nameof(alias));
                }
            }

            table.AssignAlias(alias);
        }
    }

    private void Forget(Table table)
    {
        lock (gate)
        {
            open.Remove(table);
        }
    }
}
