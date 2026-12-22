---
url: /learn/differences
title: C#Prolog and other Prolog systems - Learn Prolog - C#Prolog
$layout: CSProlog.Site.Layout.LearnLayout
---
# C#Prolog and other Prolog systems

Prolog has an ISO standard, and C#Prolog follows it in most places. But each Prolog system also has its own extras. When you copy code from a book or from the web, you may find something that C#Prolog doesn't have yet. This page lists the most common cases.

## Not available yet

| Feature | What to use instead |
| --- | --- |
| `read/1` and other input from the user | Write the input in the query |
| Files, `open/3`, and streams | The command line tool can load files with `consult/1` |
| Constraint libraries, such as CLP(FD) | Generate and test, as in chapter 8 |
| Modules | Choose names that don't clash |
| Tabling, `:- table` | Keep what is found with `assertz/1` |

What is missing can often be written in Prolog itself. For example, `my_maplist/3` below does the work of the library predicate `maplist/3`.

```prolog-run
my_maplist(_, [], []).
my_maplist(G, [X | Xs], [Y | Ys]) :- call(G, X, Y), my_maplist(G, Xs, Ys).

double(X, Y) :- Y is X * 2.

?- my_maplist(double, [1, 2, 3], L).
```

`call(G, X, Y)` calls the goal `G` with two more arguments, so `call(double, 1, Y)` runs `double(1, Y)`.

## Small differences

- **A query shows `true` and waits.** After an answer, C#Prolog always offers to look for the next one, even when there is none. Other systems often know that there are no more answers, and end the query at once.
- **Library predicates can be replaced.** If you define `append/3` or `member/2` yourself, your version replaces the one of C#Prolog. Other builtin predicates, such as `length/2`, can't be redefined.
- **Text in double quotes is a string.** SWI-Prolog does the same. In the ISO standard, `"hi"` is the list of codes `[104, 105]`. Set the flag `double_quotes` to `codes`, `chars` or `atom` to change it, as chapter 15 shows.
- **`/` gives an integer when it can.** `X is 4 / 2` gives `2`, as in SWI-Prolog. The ISO standard says `2.0`, which you get after `:- set_prolog_flag(iso, true).`
- **Error messages.** Errors are shown as the error term, such as `ERROR: error(instantiation_error,context((is)/2,_G1))`. [Chapter 7](learn/arithmetic) explains how to read it.

The [list of builtin predicates](docs/builtin-predicates) has the details of each predicate.

## What to read next

- [Learn Prolog Now!](https://lpn.swi-prolog.org/) is a free online book. It covers the same ground in more depth.
- The [SWI-Prolog manual](https://www.swi-prolog.org/pldoc/doc_for?object=manual) describes many predicates that are common in Prolog systems.
- "The Art of Prolog" by Leon Sterling and Ehud Shapiro is a classic book about programming in Prolog.
- To use C#Prolog from your own .NET program, read [Getting started](docs/getting-started) and the [C# API](docs/csharp-api).
