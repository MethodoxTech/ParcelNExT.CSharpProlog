---
url: /docs/builtin-predicates
title: Builtin predicates - C#Prolog
$layout: CSProlog.Site.Layout.DocsLayout
---
# Builtin predicates

The predicates below behave as in ISO Prolog, unless the notes say something else. Those beyond ISO Prolog behave as in the manual of SWI-Prolog. Errors are thrown as ISO error terms, such as `type_error(integer, foo)`, in `error(Error, context(Name/Arity, _))` with the builtin predicate that threw it.

## Control

| Predicates | Notes |
| --- | --- |
| `,/2`, `;/2`, `->/2`, `!/0` | Conjunction, disjunction, if-then-else, and cut. |
| `*->/2` | Soft cut. `(C *-> T ; E)` is like if-then-else, but takes every answer of `C`. |
| `\+/1`, `not/1` | Negation as failure. `not/1` is the same as `\+/1`. |
| `call/1` to `call/8` | Calls a goal, adding the extra arguments to it. A cut inside it stays inside it. |
| `once/1`, `ignore/1`, `forall/2` | |
| `true/0`, `fail/0`, `false/0` | |
| `repeat/0` | Succeeds again each time it is backtracked into. Use a cut to leave the loop. |
| `catch/3`, `throw/1` | |
| `setup_call_cleanup/3`, `call_cleanup/2` | The cleanup runs once when the goal is done: when it has no more answers, fails, is cut, or throws, and also when the query is given up or stopped. |
| `:/2` | `Module:Goal` runs the goal. All predicates share one space of names, so the module makes no difference. |

## All solutions

| Predicates | Notes |
| --- | --- |
| `findall/3` | |
| `bagof/3`, `setof/3` | Free variables group the solutions, and `^` marks variables that do not. The groups come in the standard order. |
| `findall/4` | With the rest of the list as the last argument. |
| `aggregate_all/3`, `aggregate_all/4`, `aggregate/3`, `aggregate/4` | `count`, `sum(X)`, `max(X)`, `min(X)`, `max(X, Witness)`, `min(X, Witness)`, `bag(X)`, `set(X)`, or a term of several of them, such as `r(min(X), max(X))`. |
| `limit/2`, `offset/2`, `call_nth/2`, `distinct/1`, `distinct/2`, `order_by/2` | Take some of the solutions of a goal, or change their order. |

## Unification and comparison

| Predicates | Notes |
| --- | --- |
| `=/2`, `\=/2` | |
| `unify_with_occurs_check/2` | |
| `==/2`, `\==/2` | |
| `@</2`, `@>/2`, `@=</2`, `@>=/2`, `compare/3` | The standard order of terms: variables, numbers, atoms, strings, compound terms. |
| `=@=/2`, `\=@=/2`, `subsumes_term/2`, `?=/2` | Whether terms are the same but for the names of their variables, or one is a case of the other. |

## Type checks

`var/1`, `nonvar/1`, `atom/1`, `integer/1`, `rational/1`, `rational/3`, `float/1`, `number/1`, `string/1`, `atomic/1`, `compound/1`, `callable/1`, `is_list/1`, `ground/1`, `acyclic_term/1`, `cyclic_term/1`, `is_assoc/1`.

`must_be/2` throws an error when its second argument is not of the type, and `is_of_type/2` fails. The types are those of SWI-Prolog, such as `integer`, `nonneg`, `between(1, 9)`, `oneof([a, b])`, and `list(atom)`. `type_error/2`, `domain_error/2`, and the others of that kind throw an error by themselves, and `assertion/1` throws when a goal fails.

## Arithmetic

| Predicates | Notes |
| --- | --- |
| `is/2` | |
| `=:=/2`, `=\=/2`, `</2`, `>/2`, `=</2`, `>=/2` | |
| `between/3` | The upper bound can be `inf`. |
| `succ/2`, `plus/3`, `divmod/4`, `nth_integer_root_and_remainder/4` | |
| `random/1`, `random_between/3`, `random_member/2`, `random_permutation/2`, `set_random/1` | |
| `arithmetic_function/1` | `:- arithmetic_function(double/1)` lets `double(4)` stand in an expression. `double/2` works it out. |

Arithmetic works on integers of any size, on rational numbers, and on floats. A rational number is written `1r3`, with no spaces, and is always in lowest terms: `2r6` is `1r3`, and `4r2` is the integer `2`. When a float is mixed with one of the others, the result is a float.

| Functions | Notes |
| --- | --- |
| `+`, `-`, `*`, `min`, `max`, `abs`, `sign` | |
| `/` | Gives an integer for two integers when the division is exact, and a float otherwise. `4 / 2` is `2`, and `7 / 2` is `3.5`. With the flag `iso`, it always gives a float. A rational number makes it exact: `1r2 / 3` is `1r6`. |
| `rdiv`, `rational`, `rationalize`, `numerator`, `denominator` | `1 rdiv 3` divides exactly and is `1r3`. `rational(0.1)` is exactly the value of the float, and `rationalize(0.1)` the simplest fraction that is rounded to it, `1r10`. |
| `//`, `mod`, `rem`, `div` | Integers only. |
| `**`, `^` | Give an integer for two integers, a rational number for one of those to an integer power, and a float otherwise or for a negative power of an integer. `2 ** 3` is `8`, `2r3 ** 2` is `4r9`, and `2 ** -1` is `0.5`. With the flag `iso`, `**` always gives a float, and `2 ^ -1` is an error. |
| `gcd`, `lcm`, `msb`, `popcount`, `getbit`, `powm`, `succ`, `plus` | Integers only. |
| `/\`, `\/`, `xor`, `\`, `<<`, `>>` | Integers only. |
| `float`, `float_integer_part`, `float_fractional_part` | |
| `truncate`, `trunc`, `integer`, `round`, `ceiling`, `floor` | Give an integer. `round` and `integer` round a half away from zero. |
| `sqrt`, `sin`, `cos`, `tan`, `asin`, `acos`, `atan/1`, `atan/2`, `atan2/2`, `exp`, `log/1`, `log/2`, `log2`, `sinh`, `cosh`, `tanh`, `asinh`, `acosh`, `atanh`, `cot`, `acot`, `copysign` | Give a float. |
| `random/1`, `random_float`, `cputime`, `realtime` | |
| `pi`, `e`, `inf`, `nan`, `epsilon`, `max_integer`, `min_integer` | Constants. |
| `"a"`, `[X]` | The code of the character, and the value of `X`. |

Numbers are compared by their exact values, so `1 =:= 1.0` is true, and `1r3 > 0.3333333333333333`. In the standard order, `1.0` comes before `1`. Division by zero throws `evaluation_error(zero_divisor)`. A float result that is too large throws `evaluation_error(float_overflow)`, and a result that is not a number, such as `sqrt(-1)`, throws `evaluation_error(undefined)`.

## Terms

`functor/3`, `arg/3`, `=../2`, `copy_term/2`, `term_variables/2`, `numbervars/1`, `numbervars/3`, `compound_name_arity/3`, `compound_name_arguments/3`, `nonground/2`.

`arg/3` gives every argument in turn when the first argument is unbound. A term can be as deep as memory allows, except in a browser, where one that is too deep throws `resource_error(stack)`.

## Goals that wait for a variable

| Predicates | Notes |
| --- | --- |
| `freeze/2`, `frozen/2` | `freeze(X, Goal)` runs the goal as soon as `X` has a value. |
| `dif/2` | The terms are different, and stay so: `dif(X, a), X = a` fails. |
| `when/2` | `when(Condition, Goal)`, where the condition is `nonvar(X)`, `ground(T)`, `?=(X, Y)`, or several of them with `,` and `;`. |
| `put_attr/3`, `get_attr/3`, `del_attr/2`, `attvar/1`, `term_attvars/2` | Attributes of variables. When the variable is bound, `Module:attr_unify_hook(Value, Other)` is called. |
| `copy_term/3`, `copy_term_nat/2`, `unifiable/3` | |

The name in `Module:attr_unify_hook` is given in the head of its clauses, or by `:- module(Name, [...])` at the start of the text. A solution whose variables still have something waiting says so: the answer to `dif(X, a)` is `dif(X, a)`.

## Constraints over integers

`:- use_module(library(clpfd)).` brings in CLP(FD) as SWI-Prolog's manual describes it, with its operators. Without it they are not there, so that programs that use the names for something else can be read.

| Predicates | Notes |
| --- | --- |
| `#=/2`, `#\=/2`, `#</2`, `#>/2`, `#=</2`, `#>=/2` | Between expressions with `+`, `-`, `*`, `//`, `div`, `mod`, `rem`, `^`, `abs`, `min`, `max`, and the functions of bits. They work in every direction: `7 #= X + 3` gives `X = 4`. |
| `in/2`, `ins/2`, `in_set/2` | `X in 1..5 \/ 8`, with `inf` and `sup` for no end. |
| `#\/1`, `#/\/2`, `#\//2`, `#\/2`, `#==>/2`, `#<==/2`, `#<==>/2` | Constraints about constraints. `X #> 3 #<==> B` gives `B` the value 1 or 0. |
| `label/1`, `labeling/2`, `indomain/1` | Try values. The options are `leftmost`, `ff`, `ffc`, `min`, `max`, `up`, `down`, `step`, `enum`, `bisect`, `min(E)`, and `max(E)`. |
| `all_different/1`, `all_distinct/1`, `sum/3`, `scalar_product/4`, `lex_chain/1`, `chain/2`, `tuples_in/2`, `element/3`, `global_cardinality/2`, `global_cardinality/3` | |
| `circuit/1`, `serialized/2`, `cumulative/1`, `cumulative/2`, `disjoint2/1`, `automaton/3`, `automaton/8`, `zcompare/3`, `transpose/2` | |
| `fd_var/1`, `fd_inf/2`, `fd_sup/2`, `fd_size/2`, `fd_dom/2`, `fd_set/2`, `fd_degree/2`, and the predicates on sets, such as `fdset_member/2` | |

What is known of a variable that has no value yet is part of the answer: the answer to `X #> 3` is `X in 4..sup`. From C#, `SetFiniteDomainSearch` gives `label/1` a solver to share hard searches with.

## Constraints over fractions and reals

`:- use_module(library(clpq)).` brings in CLP(Q), linear constraints over rational numbers, and `library(clpr)` CLP(R), the same with floats in and out. If a program asks for both, the last one has the names, and either can be called as in `clpq:{X > 3}`.

| Predicates | Notes |
| --- | --- |
| `{}/1` | `{2*X + 3*Y =< 16, X = Y + 1}` with `=`, `=\=`, `<`, `>`, `=<`, and `>=`, and `;` between alternatives. What is not linear, such as `{X * Y = 12}`, waits until it is. |
| `sup/2`, `inf/2`, `sup/4`, `inf/4` | The limits of an expression. They fail when there is none. |
| `maximize/1`, `minimize/1` | Have an expression be as large or as small as it can be. |
| `bb_inf/3`, `bb_inf/4`, `bb_inf/5` | The least value of an expression when some variables are integers. |
| `entailed/1` | Whether a constraint must hold. |
| `dump/3`, `ordering/1`, `clp_type/2` | |

An answer says what the constraints come to for the variables of the query, and leaves out the others.

## Database

| Predicates | Notes |
| --- | --- |
| `assertz/1`, `assert/1`, `asserta/1` | |
| `retract/1` | |
| `retractall/1` | Removes every clause whose head unifies with the argument. On an unknown predicate, it makes the predicate dynamic, as `dynamic/1` does. |
| `abolish/1` | |
| `clause/2` | |
| `current_predicate/1`, `current_predicate/2`, `predicate_property/2` | |
| `dynamic/1`, `multifile/1` | Make a predicate with no clauses, so that a call fails instead of throwing an error. |

All predicates defined by clauses can be changed with `assert` and `retract`. A running call sees the clauses that existed when it started.

A call with a value in one of its first four arguments finds its clauses with an index, which the engine makes when it is first needed. Facts with 100,000 clauses are fine, whichever of these arguments is known.

`Head => Body` and `Head, Guard => Body` are rules as in SWI-Prolog. The head must match without giving a value to a variable of the call, no other clause is tried after that, and a call that no rule matches is an error.

## Tabled predicates

`:- table path/2.` has the engine keep the answers of each different call of `path/2`. A call that comes back to itself reads the answers that there are so far instead of running the rules again, so rules can go round in circles, and what was worked out once is not worked out again:

```prolog
:- table path/2.

path(X, Y) :- edge(X, Y).
path(X, Y) :- path(X, Z), edge(Z, Y).
```

This ends whether or not the edges have loops, gives each answer once, and works with the recursive call in any place, first as well as last.

| Predicates | Notes |
| --- | --- |
| `table/1` | Takes `Name/Arity`, `Name//Arity` for a grammar rule, and several of them with commas or in a list. |
| `table/1` with modes | `:- table cost(_, _, min).` keeps one answer for each value of the arguments with `_`, the one with the least third argument. The other modes are `max`, `first`, `lattice(P/3)`, where `P(Kept, New, Result)` makes one value of two, and `po(P/2)`, where `P(Kept, New)` says that the new one is better. The least of terms such as `Cost-Route` is the one with the least cost, which brings its route along. |
| `tnot/1` | The same as `\+/1`. |
| `undefined/0` | Neither true nor false. |
| `call_delays/2` | Calls a goal and says whether the answer is `true` or `undefined`. |
| `abolish_all_tables/0` | Forgets all answers. |

The answers are worked out anew when a clause that they came from has been added or removed since, so there is nothing to forget by hand. What a rule reads from somewhere else, such as a global variable or a file, is not noticed. All answers are worked out before the first one is given, in runs that can go over a rule more than once, so a tabled rule should not write or count anything, and one with no end of answers never gives any.

Rules can go round through a negation, too. In `win(X) :- move(X, Y), \+ win(Y).`, a position from which both players can go on forever is neither won nor lost. Such an answer is `undefined`, and says so in `Solution.Residue` (the well-founded semantics). A condition such as `( win(X) -> ... ; ... )` takes it as an answer.

A rule can also decide something by the lack of an answer in other ways: in a condition, with `findall/3`, or with a cut. When it asks for answers that depend on its own like this, they are given only if they still follow once all of them are known. If not, it is a `permission_error(complete, table, Name/Arity)`.

## Atoms and characters

`atom_length/2`, `atom_concat/3`, `sub_atom/5`, `atom_chars/2`, `atom_codes/2`, `char_code/2`, `number_chars/2`, `number_codes/2`.

Lengths and positions count Unicode code points. A number or a string can stand where an atom is expected.

## Strings and text

| Predicates | Notes |
| --- | --- |
| `string_concat/3`, `string_length/2`, `sub_string/5`, `string_code/3`, `string_lower/2`, `string_upper/2` | |
| `string_chars/2`, `string_codes/2`, `string_to_atom/2`, `atom_string/2`, `number_string/2`, `atom_number/2`, `text_to_string/2`, `text_concat/3` | Turn one form of text into another, in both directions where that makes sense. |
| `split_string/4` | `split_string("a, b", ",", " ", L)` gives `["a", "b"]`. |
| `atomic_list_concat/2`, `atomic_list_concat/3` | Joins a list. With a separator, it also splits an atom. |
| `upcase_atom/2`, `downcase_atom/2`, `char_type/2`, `code_type/2` | |

## Lists

`append/3`, `member/2`, `memberchk/2`, `length/2`, `reverse/2`, `nth0/3`, `nth1/3`, `last/2`, `select/3`, `msort/2`, `sort/2`, `sort/4`, `keysort/2`, `sum_list/2`, `max_list/2`, `min_list/2`, `numlist/3`, `list_to_set/2`, `flatten/2`.

## Global state

`b_setval/2`, `b_getval/2`, `nb_setval/2`, `nb_getval/2`, `flag/3`, `gensym/2`, `reset_gensym/0`, `reset_gensym/1`. What `b_setval/2` sets is undone on backtracking, and what `nb_setval/2` sets stays, also for the next query.

## Library predicates

Every predicate that is not in ISO Prolog is a library predicate, and so are `append/3`, `member/2`, `memberchk/2`, `reverse/2`, `nth0/3`, `nth1/3`, `last/2`, and `select/3`. If your program defines its own clauses for one of them, your definition replaces it in your program. The other library predicates go on using theirs.

## Flags

`current_prolog_flag/2`, `set_prolog_flag/2`. The flags are `occurs_check`, `iso`, and `double_quotes` (which can be changed), and `bounded`, `max_arity`, and `integer_rounding_function`. `double_quotes` takes `string` (the default), `codes`, `chars`, or `atom`.

## Time

`get_time/1`, and `statistics/2` with `runtime`, `cputime`, `walltime`, and the like.

## Debugging

`trace/0`, `notrace/0`, `spy/1`, `nospy/1`. `spy/1` and `nospy/1` take `Name/Arity`, `Name` for all arities, or a list of them. They only choose which calls are reported. The host shows the report, such as the [command line tool](docs/cli) or the playground. In a C# app without a tracer, they do nothing. See [C# API](docs/csharp-api).

## In the CSProlog.Syntax package

| Predicates | Notes |
| --- | --- |
| `op/3`, `current_op/3` | |
| `write/1`, `print/1`, `writeq/1`, `write_canonical/1`, `write_term/2` | `write_term/2` takes `quoted/1`, `ignore_ops/1`, and `numbervars/1`. |
| `nl/0`, `tab/1`, `writeln/1`, `put_char/1`, `portray_clause/1`, `print_message/2` | `nl`, `write`, `writeln`, `print`, and `writeq` also take a stream first, which can only be `user_output` or `user_error`. Both are the output of the engine. |
| `format/1`, `format/2`, `format/3` | The directives of SWI-Prolog except `~h`, with column stops. |
| `with_output_to/2` | Gives the output of a goal as `atom(A)`, `string(S)`, `codes(Cs)`, or `chars(Cs)`. |
| `term_to_atom/2`, `term_string/2`, `atom_to_term/3`, `read_term_from_atom/3` | |
| `maplist/2` to `maplist/7`, `foldl/4` to `foldl/7`, `include/3`, `exclude/3`, `partition/4`, `partition/5`, `convlist/3`, `apply/2` | |
| `>>`, `/` | Lambda expressions: `maplist([X, Y]>>(Y is X * 2), L, M)`. `Free/[X]>>Goal` shares the variables of `Free` with the clause around it. |
| `append/2`, `delete/3`, `subtract/3`, `union/3`, `intersection/3`, `subset/2`, `permutation/2`, `is_set/1`, `select/4`, `selectchk/3`, `nextto/3`, `nth0/4`, `nth1/4`, `same_length/2`, `proper_length/2`, `prefix/2`, `subseq/3`, `max_member/2`, `max_member/3`, `min_member/2`, `min_member/3`, `predsort/3`, `clumped/2` | |
| `pairs_keys_values/3`, `pairs_keys/2`, `pairs_values/2`, `transpose_pairs/2`, `map_list_to_pairs/3`, `group_pairs_by_key/2` | |
| `ord_union/2`, `ord_union/3`, `ord_subtract/3`, `ord_intersection/3`, `ord_memberchk/2`, `ord_subset/2`, and the others of that kind | Sets as sorted lists. |
| `empty_assoc/1`, `put_assoc/4`, `get_assoc/3`, `del_assoc/4`, `list_to_assoc/2`, `assoc_to_list/2`, and the others of that kind | Association lists. |
| `option/2`, `option/3`, `select_option/3`, `select_option/4`, `merge_options/3` | |
| `phrase/2`, `phrase/3` | |
| `discontiguous/1`, `initialization/1` | |
| `term_expansion/2`, `goal_expansion/2` | If your program defines them, they change the clauses and goals that are read after them. |
| `:- if(Goal)`, `:- elif(Goal)`, `:- else`, `:- endif` | Leave out a part of the text. |
| `use_module/1`, `use_module/2`, `ensure_loaded/1` | Succeed for the libraries whose predicates are here from the start, such as `library(lists)`, and bring in `library(clpfd)`, `library(clpq)`, and `library(clpr)`. |
| `module/2`, `meta_predicate/1`, `module_transparent/1`, `style_check/1`, `debug/1`, `debug/3`, `nodebug/1`, `garbage_collect/0` | Accepted, and have no effect. All predicates share one space of names. |
| `listing/0`, `listing/1` | `listing/1` takes `Name` or `Name/Arity`. `listing/0` lists all user predicates. |

## In the command line tool only

`consult/1`, `[File]`, `halt/0`, `halt/1`. See [Command line tool](docs/cli).
