namespace CSProlog;

/// <summary>
/// The name and arity that identify a predicate, such as <c>foo/2</c>.
/// </summary>
internal readonly record struct PredicateIndicator(string Name, int Arity)
{
    public static PredicateIndicator Of(Term callable) => callable switch
    {
        Atom atom => new(atom.Name, 0),
        Compound compound => new(compound.Name, compound.ArgumentSpan.Length),
        _ => throw new ArgumentException("The term must be an atom or a compound term.", nameof(callable)),
    };

    // Library predicates written in Prolog call one another by names of their own, so that a program can redefine a public one
    // without breaking the others. An error names the public one.
    public const string LibraryPrefix = "$library:";

    public PredicateIndicator WithoutLibraryPrefix() => this.Name.StartsWith(LibraryPrefix, StringComparison.Ordinal) ? this with { Name = this.Name[LibraryPrefix.Length..] } : this;

    // A clause given as Module:Head belongs to a predicate of this name. Only the hooks of attributes need it, of which each module has its own.
    public static string ModuleName(string module, string name) => module + ":" + name;

    public PredicateIndicator InModule(string module) => this with { Name = ModuleName(module, this.Name) };

    public Term ToTerm() => new Compound("/", new Atom(this.Name), new Integer(this.Arity));
}
