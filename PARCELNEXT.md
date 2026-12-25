# The Parcel NExT fork of C#Prolog

This repository is Methodox's fork of [jsakamoto/CSharpProlog](https://github.com/jsakamoto/CSharpProlog), cloned by Parcel NExT into `External/CSharpProlog` (see `External/Setup.ps1` there). Its default branch, `vnext/master`, began as upstream's `vnext7/main` and since 2026-12-21 is **a line of development of its own**: Divooka is taking logic programming seriously, and what it needs of the engine is decided and made here, whether or not upstream wants the same. Upstream is merged from only when it has something we need. `README.md`, `CLAUDE.md` and `DESIGN-DECISIONS.md` are upstream's and describe upstream; where this file says otherwise, this file is right about this repository.

Parcel NExT references `src/CSProlog.Syntax/CSProlog.Syntax.csproj`, which brings in `src/CSProlog.Core`, from its `Divooka.DSL.Prolog` package.

## What is different here

A change that differs from upstream on purpose is listed here with why, so that whoever next merges from upstream knows what to keep.

### Building for .NET 10

Upstream targets .NET 11 and C# 15; Parcel NExT targets .NET 10. Each change below is marked `Parcel NExT fork` in a comment where it is not obvious from the line itself.

- `Directory.Build.props` builds every project for .NET 10, except the site, the command line tool and its tests, whose packages (Blazor 11, PrettyPrompt 7) need .NET 11. It also silences CS8509, because the switches over `Term` are exhaustive only with closed classes.
- C# 15 closed classes: `Term`, `ChoicePoint`, `Goal` and `PredicateEntry` are `abstract` instead, and `Term` has a `private protected` constructor so that no other assembly can derive from it.
- C# 15 collection expression arguments: `[with(ReferenceEqualityComparer.Instance)]` is written as `new(ReferenceEqualityComparer.Instance)` in `Bindings.cs`, `TermWalker.cs` and `TermWriter.cs`.
- `src/CSProlog.Core/DotNet10.cs` converts a `BigInteger` to the nearest `double`. .NET 10's explicit conversion truncates, while .NET 11's rounds, so without it integers above 2^53 came out one unit in the last place low (upstream's `Is_Division_OfIntegersTooLargeForAFloat` caught it). `Arithmetic.cs` calls it in the two places that convert.

### The language: SWI-Prolog where ISO Prolog and it differ

Programs people find are written for SWI-Prolog, and so are the books, so where the standard says one thing and SWI-Prolog another this fork does what SWI-Prolog's manual says. Upstream follows the standard, and its tests for these cases are changed here. `:- set_prolog_flag(iso, true).` brings back the standard's arithmetic, and `:- set_prolog_flag(double_quotes, codes).` its double quotes.

- `"abc"` is a string, a type of its own (`PrologString`), and not a list of codes. `phrase/2` takes one as the list of its codes, which SWI-Prolog does not, so that a grammar asked with `"..."` works whichever way the flag stands.
- `4 / 2` is `2`, `2 ** 3` is `8` and `2 ^ -1` is `0.5`. The standard has `2.0`, `8.0` and an error.
- `atom_length/2`, `atom_concat/3`, `sub_atom/5` and their like take a number or a string where the standard has a type error, and `arg/3` gives every argument when it is not told which.
- `bagof/3` gives its groups in the standard order of what they are grouped by.
- An error of a builtin predicate says in its second argument which predicate it came from.
- `1e10` is a float, `1_000_000` an integer, `1r3` a rational number, and `` `abc` `` a list of codes.

### What the engine has that upstream's does not

- **The everyday predicates**, 218 of them (each number of arguments counted by itself): strings and text (`TextBuiltins.cs`), terms, lists, numbers and global variables (`EverydayBuiltins.cs`), `format/2` and output as text (`FormatText.cs`, `OutputBuiltins.cs`), `term_expansion/2`, `goal_expansion/2` and conditional compilation (`Expansion.cs`), and `maplist`, `foldl`, `aggregate_all`, association lists, `must_be` and the rest that is written in Prolog (`Library.pl`, read once a process by `PrologLibrary.cs`). The reference is `site/CSProlog.Site/Pages/Docs/BuiltinPredicates.md`. All of them are library predicates, which a program replaces by defining its own; the library calls itself by private names, so it does not notice. The soft cut `*->` is in the machine.
- **A term may be as deep as memory allows.** Copying, comparing, evaluating, reading or printing a term 100,000 deep overflowed the stack, which ends the process and cannot be caught. `DeepRecursion.cs` goes on with a new stack instead. In a browser, which has no second thread, it is a `resource_error`.
- **Cyclic terms do not hang.** `X = f(X), Y = f(Y), X = Y` never came back, nor did `length/2` of a list that is its own tail. An answer that is cyclic is shown as `X = f(X)`, where it was an error.
- **The machine holds nothing that a program is done with.** Upstream keeps every value in a dictionary of the query and every binding on the trail for as long as the query runs, up to 2,400 bytes for each step of a recursion. Here a variable holds its own value (`Var.Value`), the trail records only what a choice point could need (`Bindings.cs`), and a built-in says when its answer is the last one (`PredicateContext.Last`), so that `append/3` leaves no choice behind. Ten million steps hold nothing. A query works on a copy of the term it is given, since a variable can now be in only one query.
- **Clauses are found by an index** on any of the first four arguments, made when a call first needs it (`ClauseList.cs`). A call still sees the clauses that there were when it began.
- **Attributed variables**, with `freeze/2`, `dif/2` and `when/2` on them (`AttributeBuiltins.cs` and `Library.pl`), and `Solution.Residue`, which says what an answer still depends on.
- **Tabling**, `:- table path/2.`, with the modes `min`, `max`, `first`, `lattice(P/3)` and `po(P/2)`, `tnot/1`, and `undefined` for what is neither true nor false (`Table.cs`, `Machine.Tabling.cs`, `TableBuiltins.cs`). It is linear tabling: the rules of a call that needs answers which are not there yet run again when they are, where SWI-Prolog puts the rest of each rule aside and takes it up for every new answer. That needs no copies of what is to be done next, a cut keeps its meaning, and it can be read in one sitting. Its price is that a rule can run more than once: a loop of 400 places asked in the slowest way, with the recursive call last, takes 0.2 s, and one of 10,000 with the recursive call first 0.1 s. Four things are different from SWI-Prolog, on purpose:
  - Tables follow the clauses. When a clause that an answer came from is added or removed, the next call works it out anew, with no `incremental` to ask for and no `abolish_all_tables` to forget. Divooka asks the same database again and again while its facts change, and a stale answer looks like any other.
  - Rules that decide something by the lack of an answer which depends on them (a condition, `findall/3`, a cut) get an error when the answer does not hold up, where SWI-Prolog gives what the order of the rules happens to give. A round over all the rules with every answer known is what checks it, and only rules that do this pay for it.
  - `sum` and `last` are not modes. What they give depends on how often and in which order the rules run.
  - `table` and `as` are operators only in the directive, so `on(cup, table)` is still written as it was.
- **`setup_call_cleanup/3`**, rules (`Head => Body`), and `Module:Goal`. There are no modules: the name is accepted and all predicates share one space, except the hooks of attributes, of which each module has its own.

- **`PrologSyntax.Outline`** (`OutlineReader.cs`) reads a program and runs none of it: which predicates it defines and with what arguments, what its comments say, and which libraries it asks for that are not there. `PrologOutline.FindUndefined` finds what a goal calls that is nowhere. `PrologSyntax.FindVariables` finds the variables of a piece of text. Divooka's Relations graphs offer the predicates of a pasted database while it is being edited, and editing must not run anything.
- **`PrologEngine.Revision`** grows whenever a program changes what outlives a query, so that a host knows whether an engine it keeps is still as the program left it.
- **Rational numbers** (`Rational.cs`): `1r3`, `rdiv`, `rationalize`, and exact arithmetic with them. `1 / 3` is still a float, as in SWI-Prolog unless it is told otherwise.
- **CLP(FD)**, `library(clpfd)`: constraints over integers, in `Constraints/` of the syntax package. It is written from SWI-Prolog's manual and not from its source, and gives the answers that the manual shows. The operators are there only once a program has asked for the library. A hard `labeling/2` takes turns with a solver that the host gives the engine (`FiniteDomainSearch`); Divooka gives it `Divooka.Optimization.Constraints`.
- **CLP(Q) and CLP(R)**, `library(clpq)` and `library(clpr)`: linear constraints over fractions, solved exactly (`LinearStore.cs`), and the same with floats in and out. The predicates and what they mean are those of Christian Holzbaur's system, which SWI-Prolog and SICStus Prolog have; the code is not. An answer writes inequalities without fractions in front of the variables, `{2*X+Y=<16}` where the manual of SICStus Prolog shows `{X+1/2*Y=<8}`.

What is still missing is in Parcel NExT's `Design/LogicProgramming.md`, with a program that counts it (`Experiments/LogicProgramming/EngineProbe`).

## Merging from upstream, when needed

Nothing here keeps up with upstream for its own sake. Look at what it has done when we want something it has, such as a fault fixed that we have too, and take that: one commit with `git cherry-pick -n`, or everything as below. What a change of upstream's would undo here is not taken.

The last of upstream taken whole is **d974f84** (7.2.0, 2026-12-12), and it is in this branch's history. To take everything since:

```
git remote add upstream https://github.com/jsakamoto/CSharpProlog.git   # once
git fetch upstream vnext7/main
git switch -c merge-upstream origin/vnext/master
git merge upstream/vnext7/main
```

**Bring it in as a merge commit, never squashed.** A squash keeps the files and drops upstream's commits from the history, so git no longer knows that they are here, and the next merge conflicts over all of them: 37 places for 7.2.0, which came after 7.0.1 had been squashed. Our own work is squashed as everywhere else, which does no harm. The repository allows only squashed pull requests today, so either allow merge commits in its settings for that one or push the merge to `vnext/master` directly. If one is squashed all the same, the files are right and only the history is short; put it back with a commit that changes nothing, naming the commit of upstream's that was taken:

```
git merge -s ours <that commit>
```

`git diff --stat upstream/vnext7/main` afterwards shows what is different here.

Conflicts come from what is listed above, and will be more the further the two lines part. If upstream has started using another .NET 11 API or C# 15 feature, back-port it the same way and add it to the list. Then, with only a .NET 10 SDK installed, check that the libraries and their tests still build and pass:

```
dotnet test --project tests/CSProlog.Core.Test/CSProlog.Core.Test.csproj
dotnet test --project tests/CSProlog.Syntax.Test/CSProlog.Syntax.Test.csproj
dotnet test --project tests/CSProlog.Interaction.Test/CSProlog.Interaction.Test.csproj
```

If upstream's API changed, `Divooka.DSL.Prolog` in Parcel NExT is the one place that needs to follow it.

A change that upstream may want is still worth offering, each by itself with its measurement; whether it is taken decides nothing here. The Mozilla Public License 2.0 asks that changes to its files stay under it and open, which this repository does.

## History

Before v7 this fork was a modernised copy of the old engine (v6, originally by John Pool), used under the LGPL-3.0 with the author's permission for commercial use. Upstream's v7 is a rewrite from scratch under the Mozilla Public License 2.0 that contains none of that code, and the fork's earlier history is in this repository before the commit that brought v7 in.
