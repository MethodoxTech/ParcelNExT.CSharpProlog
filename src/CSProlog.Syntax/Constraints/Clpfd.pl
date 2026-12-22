% The predicates of library(clpfd) that are written in Prolog. PrologLibrary.cs reads this text, as it does Library.pl, and the same holds for it:
% a name that ends with an underscore is a helper, which programs cannot call.

transpose(Rows, Columns) :- must_be(list, Rows), transpose_(Rows, Columns).
transpose_([], []).
transpose_([Row|Rows], Columns) :- transpose_rest_(Row, [Row|Rows], Columns).
transpose_rest_([], _, []).
transpose_rest_([_|Row], Rows, [Column|Columns]) :- transpose_first_(Rows, Column, Rest), transpose_rest_(Row, Rest, Columns).
transpose_first_([], [], []).
transpose_first_([[X|Row]|Rows], [X|Column], [Row|Rest]) :- transpose_first_(Rows, Column, Rest).

fdset_member(X, Set) :- fdset_to_list(Set, Xs), member(X, Xs).

% While the order is not known, a number stands for it: 0 for <, 1 for = and 2 for >.
zcompare(Order, A, B) :-
    X #= A, Y #= B,
    (   nonvar(Order) -> ordered_(Order, X, Y)
    ;   N in 0..2,
        X #< Y #<==> N #= 0,
        X #= Y #<==> N #= 1,
        X #> Y #<==> N #= 2,
        freeze(Order, ( var(N) -> order_number_(Order, N) ; true )),
        freeze(N, order_number_(Order, N))
    ).
ordered_(<, X, Y) :- X #< Y.
ordered_(=, X, Y) :- X #= Y.
ordered_(>, X, Y) :- X #> Y.
order_number_(<, 0).
order_number_(=, 1).
order_number_(>, 2).

automaton(Vs, Nodes, Arcs) :- automaton(Vs, _, Vs, Nodes, Arcs, [], [], _).

% Every arc has a number. The state before, the label, the state after and the number of the arc taken are a row of a table, and each counter after is
% the one of what the arcs make of the counters before that the number says.
automaton(Sequence, Template, Labels, Nodes, Arcs, Counters, Initials, Finals) :-
    must_be(list, Sequence), must_be(list, Labels), must_be(list, Nodes), must_be(list, Arcs), must_be(list, Counters), must_be(list, Initials),
    findall(N, automaton_node_(Nodes, Arcs, N), Ns0), sort(Ns0, Ns),
    findall(I, ( member(source(N), Nodes), nth1(I, Ns, N) ), Sources),
    findall(I, ( member(sink(N), Nodes), nth1(I, Ns, N) ), Sinks),
    automaton_rows_(Arcs, Ns, 1, Rows),
    automaton_end_(Sources, S0), automaton_end_(Sinks, S),
    automaton_steps_(Sequence, Labels, Template, Rows, Arcs, Counters, S0, S, Initials, Finals).
automaton_node_(Nodes, _, N) :- ( member(source(N), Nodes) ; member(sink(N), Nodes) ).
automaton_node_(_, Arcs, N) :- member(Arc, Arcs), ( arg(1, Arc, N) ; arg(3, Arc, N) ).
automaton_rows_([], _, _, []).
automaton_rows_([Arc|Arcs], Ns, K, [[A, Label, B, K]|Rows]) :-
    arg(1, Arc, From), arg(2, Arc, Label), arg(3, Arc, To),
    nth1(A, Ns, From0), From0 == From, !, nth1(B, Ns, To0), To0 == To, !,
    K1 is K + 1, automaton_rows_(Arcs, Ns, K1, Rows).
automaton_end_(Numbers, State) :- findall([N], member(N, Numbers), Rows), tuples_in([[State]], Rows).
automaton_steps_([], [], _, _, _, _, S, S1, Values, Values) :- S #= S1.
automaton_steps_([X|Xs], [Label|Labels], Template, Rows, Arcs, Counters, S0, S, Values0, Values) :-
    tuples_in([[S0, Label, S1, K]], Rows),
    (   Counters == [] -> Values1 = Values0
    ;   copy_term(Template-Counters-Arcs, X-Values0-Own),
        same_length(Counters, Values1),
        automaton_count_(Values1, 1, Values0, Own, K)
    ),
    automaton_steps_(Xs, Labels, Template, Rows, Arcs, Counters, S1, S, Values1, Values).
automaton_count_([], _, _, _, _).
automaton_count_([V|Vs], I, Values0, Arcs, K) :-
    nth1(I, Values0, Same),
    automaton_made_(Arcs, I, Same, Made),
    element(K, Made, V),
    I1 is I + 1, automaton_count_(Vs, I1, Values0, Arcs, K).
automaton_made_([], _, _, []).
automaton_made_([Arc|Arcs], I, Same, [M|Ms]) :-
    (   Arc = arc(_, _, _, Counts) -> nth1(I, Counts, Expression) ; Expression = Same ),
    M #= Expression, automaton_made_(Arcs, I, Same, Ms).
