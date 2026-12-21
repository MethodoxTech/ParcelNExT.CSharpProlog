# The Parcel NExT fork of C#Prolog

This repository is Methodox's fork of [jsakamoto/CSharpProlog](https://github.com/jsakamoto/CSharpProlog), cloned by Parcel NExT into `External/CSharpProlog` (see `External/Setup.ps1` there). Its default branch, `vnext/master`, follows upstream's `vnext7/main` and carries only what Parcel NExT needs on top of it. Everything else in this repository, including `README.md` and `CLAUDE.md`, is upstream's and describes upstream.

Parcel NExT references `src/CSProlog.Syntax/CSProlog.Syntax.csproj`, which brings in `src/CSProlog.Core`, from its `Divooka.DSL.Prolog` package.

## What this fork adds

Upstream targets .NET 11 and C# 15; Parcel NExT targets .NET 10. Each change below is marked `Parcel NExT fork` in a comment where it is not obvious from the line itself.

- `Directory.Build.props` builds every project for .NET 10, except the site, the command line tool and its tests, whose packages (Blazor 11, PrettyPrompt 7) need .NET 11. It also silences CS8509, because the switches over `Term` are exhaustive only with closed classes.
- C# 15 closed classes: `Term`, `ChoicePoint`, `Goal` and `PredicateEntry` are `abstract` instead, and `Term` has a `private protected` constructor so that no other assembly can derive from it.
- C# 15 collection expression arguments: `[with(ReferenceEqualityComparer.Instance)]` is written as `new(ReferenceEqualityComparer.Instance)` in `Bindings.cs`, `TermWalker.cs` and `TermWriter.cs`.
- `src/CSProlog.Core/DotNet10.cs` converts a `BigInteger` to the nearest `double`. .NET 10's explicit conversion truncates, while .NET 11's rounds, so without it integers above 2^53 came out one unit in the last place low (upstream's `Is_Division_OfIntegersTooLargeForAFloat` caught it). `Arithmetic.cs` calls it in the two places that convert.

## Following upstream

This fork follows upstream at **d974f84** (7.2.0, 2026-12-12). Bring in what upstream has done since, and put its new commit in this line:

```
git remote add upstream https://github.com/jsakamoto/CSharpProlog.git   # once
git fetch upstream vnext7/main
git switch -c follow-upstream origin/vnext/master
git diff --binary d974f84 upstream/vnext7/main | git apply -3 --index
```

A patch rather than `git merge`, because this repository squashes its pull requests: a squash keeps the files and drops upstream's commits from the history, so git takes the engine of 2020 for the last thing the two have in common, and a merge from upstream conflicts (in 37 places for 7.2.0). The patch needs only the commit named above, so it works however a pull request is merged. `git diff --stat upstream/vnext7/main` afterwards shows what this fork carries: the files listed above, and nothing else.

Conflicts can only come from the lines listed above. If upstream has started using another .NET 11 API or C# 15 feature, back-port it the same way and add it to the list. Then, with only a .NET 10 SDK installed, check that the libraries and their tests still build and pass:

```
dotnet test --project tests/CSProlog.Core.Test/CSProlog.Core.Test.csproj
dotnet test --project tests/CSProlog.Syntax.Test/CSProlog.Syntax.Test.csproj
dotnet test --project tests/CSProlog.Interaction.Test/CSProlog.Interaction.Test.csproj
```

If upstream's API changed, `Divooka.DSL.Prolog` in Parcel NExT is the one place that needs to follow it.

When Parcel NExT moves to .NET 11 or later, this fork can be dropped in favour of the `CSProlog` package on NuGet.

## History

Before v7 this fork was a modernised copy of the old engine (v6, originally by John Pool), used under the LGPL-3.0 with the author's permission for commercial use. Upstream's v7 is a rewrite from scratch under the Mozilla Public License 2.0 that contains none of that code, and the fork's earlier history is in this repository before the commit that brought v7 in.
