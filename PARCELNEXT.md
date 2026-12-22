# The Parcel NExT fork of C#Prolog

This repository is Methodox's fork of [jsakamoto/CSharpProlog](https://github.com/jsakamoto/CSharpProlog), cloned by Parcel NExT into `External/CSharpProlog` (see `External/Setup.ps1` there). Its default branch, `vnext/master`, began as upstream's `vnext7/main` and since 2026-12-21 is **a line of development of its own**: Divooka is taking logic programming seriously, and what it needs of the engine is decided and made here, whether or not upstream wants the same. Upstream is merged from only when it has something we need. `README.md`, `CLAUDE.md` and `DESIGN-DECISIONS.md` are upstream's and describe upstream; where this file says otherwise, this file is right about this repository.

Parcel NExT references `src/CSProlog.Syntax/CSProlog.Syntax.csproj`, which brings in `src/CSProlog.Core`, from its `Divooka.DSL.Prolog` package.

## What is different here

A change that differs from upstream on purpose is listed here with why, so that whoever next merges from upstream knows what to keep. So far that is only what building for .NET 10 takes: upstream targets .NET 11 and C# 15; Parcel NExT targets .NET 10. Each change below is marked `Parcel NExT fork` in a comment where it is not obvious from the line itself.

- `Directory.Build.props` builds every project for .NET 10, except the site, the command line tool and its tests, whose packages (Blazor 11, PrettyPrompt 7) need .NET 11. It also silences CS8509, because the switches over `Term` are exhaustive only with closed classes.
- C# 15 closed classes: `Term`, `ChoicePoint`, `Goal` and `PredicateEntry` are `abstract` instead, and `Term` has a `private protected` constructor so that no other assembly can derive from it.
- C# 15 collection expression arguments: `[with(ReferenceEqualityComparer.Instance)]` is written as `new(ReferenceEqualityComparer.Instance)` in `Bindings.cs`, `TermWalker.cs` and `TermWriter.cs`.
- `src/CSProlog.Core/DotNet10.cs` converts a `BigInteger` to the nearest `double`. .NET 10's explicit conversion truncates, while .NET 11's rounds, so without it integers above 2^53 came out one unit in the last place low (upstream's `Is_Division_OfIntegersTooLargeForAFloat` caught it). `Arithmetic.cs` calls it in the two places that convert.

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
