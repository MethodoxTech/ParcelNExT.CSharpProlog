% The predicates of C#Prolog that are written in Prolog. PrologLibrary.cs reads this text.
%
% They work as SWI-Prolog documents its predicates of the same names, and are written anew here.
% A name that ends with an underscore is a helper, which programs cannot call.
% Every call to a library predicate in a body becomes a call by a private name, so a program can define its own append/3
% without breaking the ones here. A closure given to call/N keeps its name, so none of the clauses here pass one of their own.

% ---- Applying a predicate to lists ----

maplist(G, As) :- maplist_(As, G).
maplist_([], _).
maplist_([A|As], G) :- call(G, A), maplist_(As, G).

maplist(G, As, Bs) :- maplist_(As, Bs, G).
maplist_([], [], _).
maplist_([A|As], [B|Bs], G) :- call(G, A, B), maplist_(As, Bs, G).

maplist(G, As, Bs, Cs) :- maplist_(As, Bs, Cs, G).
maplist_([], [], [], _).
maplist_([A|As], [B|Bs], [C|Cs], G) :- call(G, A, B, C), maplist_(As, Bs, Cs, G).

maplist(G, As, Bs, Cs, Ds) :- maplist_(As, Bs, Cs, Ds, G).
maplist_([], [], [], [], _).
maplist_([A|As], [B|Bs], [C|Cs], [D|Ds], G) :- call(G, A, B, C, D), maplist_(As, Bs, Cs, Ds, G).

maplist(G, As, Bs, Cs, Ds, Es) :- maplist_(As, Bs, Cs, Ds, Es, G).
maplist_([], [], [], [], [], _).
maplist_([A|As], [B|Bs], [C|Cs], [D|Ds], [E|Es], G) :- call(G, A, B, C, D, E), maplist_(As, Bs, Cs, Ds, Es, G).

maplist(G, As, Bs, Cs, Ds, Es, Fs) :- maplist_(As, Bs, Cs, Ds, Es, Fs, G).
maplist_([], [], [], [], [], [], _).
maplist_([A|As], [B|Bs], [C|Cs], [D|Ds], [E|Es], [F|Fs], G) :- call(G, A, B, C, D, E, F), maplist_(As, Bs, Cs, Ds, Es, Fs, G).

foldl(G, As, V0, V) :- foldl_(As, G, V0, V).
foldl_([], _, V, V).
foldl_([A|As], G, V0, V) :- call(G, A, V0, V1), foldl_(As, G, V1, V).

foldl(G, As, Bs, V0, V) :- foldl_(As, Bs, G, V0, V).
foldl_([], [], _, V, V).
foldl_([A|As], [B|Bs], G, V0, V) :- call(G, A, B, V0, V1), foldl_(As, Bs, G, V1, V).

foldl(G, As, Bs, Cs, V0, V) :- foldl_(As, Bs, Cs, G, V0, V).
foldl_([], [], [], _, V, V).
foldl_([A|As], [B|Bs], [C|Cs], G, V0, V) :- call(G, A, B, C, V0, V1), foldl_(As, Bs, Cs, G, V1, V).

foldl(G, As, Bs, Cs, Ds, V0, V) :- foldl_(As, Bs, Cs, Ds, G, V0, V).
foldl_([], [], [], [], _, V, V).
foldl_([A|As], [B|Bs], [C|Cs], [D|Ds], G, V0, V) :- call(G, A, B, C, D, V0, V1), foldl_(As, Bs, Cs, Ds, G, V1, V).

include(G, As, Kept) :- include_(As, G, Kept).
include_([], _, []).
include_([A|As], G, Kept) :- ( call(G, A) -> Kept = [A|Rest] ; Kept = Rest ), include_(As, G, Rest).

exclude(G, As, Kept) :- exclude_(As, G, Kept).
exclude_([], _, []).
exclude_([A|As], G, Kept) :- ( call(G, A) -> Kept = Rest ; Kept = [A|Rest] ), exclude_(As, G, Rest).

partition(G, As, In, Out) :- partition_(As, G, In, Out).
partition_([], _, [], []).
partition_([A|As], G, In, Out) :-
    (   call(G, A)
    ->  In = [A|In1], Out = Out1
    ;   In = In1, Out = [A|Out1]
    ),
    partition_(As, G, In1, Out1).

partition(G, As, Less, Equal, Greater) :- partition_(As, G, Less, Equal, Greater).
partition_([], _, [], [], []).
partition_([A|As], G, Less, Equal, Greater) :-
    call(G, A, Order),
    must_be(order, Order),
    partition_(Order, A, Less, Equal, Greater, Less1, Equal1, Greater1),
    partition_(As, G, Less1, Equal1, Greater1).
partition_(<, A, [A|L], E, G, L, E, G).
partition_(=, A, L, [A|E], G, L, E, G).
partition_(>, A, L, E, [A|G], L, E, G).

convlist(G, As, Bs) :- convlist_(As, G, Bs).
convlist_([], _, []).
convlist_([A|As], G, Bs) :- ( call(G, A, B) -> Bs = [B|Rest] ; Bs = Rest ), convlist_(As, G, Rest).

apply(G, Extra) :- G =.. L0, append(L0, Extra, L), Call =.. L, call(Call).

% ---- Lists ----

append(Lists, List) :- must_be(list, Lists), append_(Lists, List).
append_([], []).
append_([L|Ls], As) :- append(L, Rest, As), append_(Ls, Rest).

delete([], _, []).
delete([A|As], X, Kept) :- ( A \= X -> Kept = [A|Rest] ; Kept = Rest ), delete(As, X, Rest).

subtract([], _, []).
subtract([A|As], Bs, Kept) :- ( memberchk(A, Bs) -> Kept = Rest ; Kept = [A|Rest] ), subtract(As, Bs, Rest).

intersection([], _, []).
intersection([A|As], Bs, Kept) :- ( memberchk(A, Bs) -> Kept = [A|Rest] ; Kept = Rest ), intersection(As, Bs, Rest).

union([], Bs, Bs).
union([A|As], Bs, All) :- ( memberchk(A, Bs) -> All = Rest ; All = [A|Rest] ), union(As, Bs, Rest).

subset([], _).
subset([A|As], Bs) :- memberchk(A, Bs), subset(As, Bs).

is_set(Set) :- is_list(Set), length(Set, N), sort(Set, Sorted), length(Sorted, N).

permutation(As, Bs) :-
    (   is_list(As) -> length(As, N), length(Bs, N)
    ;   is_list(Bs) -> length(Bs, N), length(As, N)
    ;   true
    ),
    permutation_(As, Bs).
permutation_([], []).
permutation_(As, [B|Bs]) :- select(B, As, Rest), permutation_(Rest, Bs).

select(X, Xs, Y, Ys) :- select_(Xs, X, Y, Ys).
select_([X|T], X, Y, [Y|T]).
select_([H|Xs], X, Y, [H|Ys]) :- select_(Xs, X, Y, Ys).

selectchk(X, Xs, Rest) :- select(X, Xs, Rest), !.

nextto(X, Y, [X,Y|_]).
nextto(X, Y, [_|Rest]) :- nextto(X, Y, Rest).

nth0(I, Xs, X, Rest) :- nth_(I, 0, Xs, X, Rest).
nth1(I, Xs, X, Rest) :- nth_(I, 1, Xs, X, Rest).
nth_(I, From, Xs, X, Rest) :-
    integer(I), !,
    Skip is I - From, Skip >= 0,
    nth_skip_(Skip, Xs, X, Rest).
nth_(I, From, Xs, X, Rest) :- var(I), nth_each_(Xs, X, Rest, From, I).
nth_skip_(0, Xs, X, Rest) :- !, Xs = [X|Rest].
nth_skip_(N, [Y|Xs], X, [Y|Rest]) :- M is N - 1, nth_skip_(M, Xs, X, Rest).
nth_each_([X|Rest], X, Rest, I, I).
nth_each_([Y|Xs], X, [Y|Rest], I0, I) :- I1 is I0 + 1, nth_each_(Xs, X, Rest, I1, I).

same_length([], []).
same_length([_|As], [_|Bs]) :- same_length(As, Bs).

proper_length(List, N) :- is_list(List), length(List, N).

prefix([], _).
prefix([A|As], [A|Bs]) :- prefix(As, Bs).

subseq([], [], []).
subseq([H|T], Sub, [H|Rest]) :- subseq(T, Sub, Rest).
subseq([H|T], [H|Sub], Rest) :- subseq(T, Sub, Rest).

max_member(Max, List) :- max_member_(List, Max).
max_member_([H|T], Max) :- max_member_(T, H, Max).
max_member_([], Max, Max).
max_member_([H|T], Max0, Max) :- ( H @> Max0 -> max_member_(T, H, Max) ; max_member_(T, Max0, Max) ).

min_member(Min, List) :- min_member_(List, Min).
min_member_([H|T], Min) :- min_member_(T, H, Min).
min_member_([], Min, Min).
min_member_([H|T], Min0, Min) :- ( H @< Min0 -> min_member_(T, H, Min) ; min_member_(T, Min0, Min) ).

max_member(G, Max, List) :- best_member_(List, G, Max).
min_member(G, Min, List) :- worst_member_(List, G, Min).
best_member_([H|T], G, Max) :- best_member_(T, G, H, Max).
best_member_([], _, Max, Max).
best_member_([H|T], G, Max0, Max) :- ( call(G, H, Max0) -> best_member_(T, G, Max0, Max) ; best_member_(T, G, H, Max) ).
worst_member_([H|T], G, Min) :- worst_member_(T, G, H, Min).
worst_member_([], _, Min, Min).
worst_member_([H|T], G, Min0, Min) :- ( call(G, H, Min0) -> worst_member_(T, G, H, Min) ; worst_member_(T, G, Min0, Min) ).

% Sorts with a predicate that gives <, > or =. Elements for which it gives = are kept once.
predsort(G, List, Sorted) :-
    length(List, N),
    predsort_(N, G, List, _, Sorted).
predsort_(0, _, List, List, []) :- !.
predsort_(1, _, [A|List], List, [A]) :- !.
predsort_(2, G, [A,B|List], List, Sorted) :- !, call(G, Order, A, B), predsort_two_(Order, A, B, Sorted).
predsort_(N, G, List0, List, Sorted) :-
    Half is N // 2, Rest is N - Half,
    predsort_(Half, G, List0, List1, As),
    predsort_(Rest, G, List1, List, Bs),
    predmerge_(As, Bs, G, Sorted).
predsort_two_(<, A, B, [A,B]).
predsort_two_(=, A, _, [A]).
predsort_two_(>, A, B, [B,A]).
predmerge_([], Bs, _, Bs) :- !.
predmerge_(As, [], _, As) :- !.
predmerge_([A|As], [B|Bs], G, Sorted) :- call(G, Order, A, B), !, predmerge_(Order, A, As, B, Bs, G, Sorted).
predmerge_(<, A, As, B, Bs, G, [A|Sorted]) :- predmerge_(As, [B|Bs], G, Sorted).
predmerge_(=, A, As, _, Bs, G, [A|Sorted]) :- predmerge_(As, Bs, G, Sorted).
predmerge_(>, A, As, B, Bs, G, [B|Sorted]) :- predmerge_([A|As], Bs, G, Sorted).

% [a,a,b] becomes [a-2,b-1].
clumped([], []).
clumped([A|As], [A-N|Rest]) :- clumped_(As, A, 1, N, Bs), clumped(Bs, Rest).
clumped_([B|As], A, N0, N, Rest) :- A == B, !, N1 is N0 + 1, clumped_(As, A, N1, N, Rest).
clumped_(As, _, N, N, As).

% ---- Pairs ----

pairs_keys_values([], [], []).
pairs_keys_values([K-V|Ps], [K|Ks], [V|Vs]) :- pairs_keys_values(Ps, Ks, Vs).

pairs_keys([], []).
pairs_keys([K-_|Ps], [K|Ks]) :- pairs_keys(Ps, Ks).

pairs_values([], []).
pairs_values([_-V|Ps], [V|Vs]) :- pairs_values(Ps, Vs).

transpose_pairs(Pairs, Transposed) :- transpose_pairs_(Pairs, Flipped), keysort(Flipped, Transposed).
transpose_pairs_([], []).
transpose_pairs_([K-V|Ps], [V-K|Qs]) :- transpose_pairs_(Ps, Qs).

map_list_to_pairs(G, List, Pairs) :- map_list_to_pairs_(List, G, Pairs).
map_list_to_pairs_([], _, []).
map_list_to_pairs_([A|As], G, [K-A|Ps]) :- call(G, A, K), map_list_to_pairs_(As, G, Ps).

% Neighbouring pairs with the same key, as keysort/2 leaves them.
group_pairs_by_key([], []).
group_pairs_by_key([K-V|Ps], [K-[V|Vs]|Groups]) :- group_pairs_by_key_(Ps, K, Vs, Rest), group_pairs_by_key(Rest, Groups).
group_pairs_by_key_([K1-V|Ps], K, [V|Vs], Rest) :- K1 == K, !, group_pairs_by_key_(Ps, K, Vs, Rest).
group_pairs_by_key_(Ps, _, [], Ps).

% ---- Ordered sets: sorted lists without duplicates ----

ord_empty([]).
is_ordset(Set) :- is_list(Set), sort(Set, Sorted), Set == Sorted.
ord_union(A, B, C) :- append(A, B, L), sort(L, C).
ord_union(Sets, Set) :- append(Sets, L), sort(L, Set).
ord_add_element(Set, X, With) :- ord_union(Set, [X], With).
ord_insert(Set, X, With) :- ord_union(Set, [X], With).
ord_del_element(Set, X, Without) :- ord_subtract(Set, [X], Without).
ord_memberchk(X, [Y|Ys]) :- compare(Order, X, Y), ord_memberchk_(Order, X, Ys).
ord_memberchk_(=, _, _).
ord_memberchk_(>, X, Ys) :- ord_memberchk(X, Ys).
ord_subtract([], _, []) :- !.
ord_subtract(As, [], As) :- !.
ord_subtract([A|As], [B|Bs], Rest) :- compare(Order, A, B), ord_subtract_(Order, A, As, B, Bs, Rest).
ord_subtract_(<, A, As, B, Bs, [A|Rest]) :- ord_subtract(As, [B|Bs], Rest).
ord_subtract_(=, _, As, _, Bs, Rest) :- ord_subtract(As, Bs, Rest).
ord_subtract_(>, A, As, _, Bs, Rest) :- ord_subtract([A|As], Bs, Rest).
ord_intersection([], _, []) :- !.
ord_intersection(_, [], []) :- !.
ord_intersection([A|As], [B|Bs], Both) :- compare(Order, A, B), ord_intersection_(Order, A, As, B, Bs, Both).
ord_intersection_(<, _, As, B, Bs, Both) :- ord_intersection(As, [B|Bs], Both).
ord_intersection_(=, A, As, _, Bs, [A|Both]) :- ord_intersection(As, Bs, Both).
ord_intersection_(>, A, As, _, Bs, Both) :- ord_intersection([A|As], Bs, Both).
ord_symdiff(A, B, C) :- ord_subtract(A, B, AB), ord_subtract(B, A, BA), ord_union(AB, BA, C).
ord_subset(A, B) :- ord_subtract(A, B, []).
ord_disjoint(A, B) :- ord_intersection(A, B, []).
ord_intersect(A, B) :- ord_intersection(A, B, [_|_]).
ord_seteq(A, B) :- A == B.

% ---- Association lists: balanced trees. t is the empty one, and t(Key, Value, Height, Left, Right) a node ----

empty_assoc(t).

get_assoc(Key, t(K,V,_,L,R), Value) :- compare(Order, Key, K), get_assoc_(Order, Key, V, L, R, Value).
get_assoc_(=, _, V, _, _, V).
get_assoc_(<, Key, _, L, _, V) :- get_assoc(Key, L, V).
get_assoc_(>, Key, _, _, R, V) :- get_assoc(Key, R, V).

put_assoc(Key, Assoc0, Value, Assoc) :- put_assoc_(Assoc0, Key, Value, Assoc).
put_assoc_(t, Key, Value, t(Key,Value,1,t,t)).
put_assoc_(t(K,V,H,L,R), Key, Value, Assoc) :- compare(Order, Key, K), put_assoc_(Order, Key, Value, K, V, H, L, R, Assoc).
put_assoc_(=, Key, Value, _, _, H, L, R, t(Key,Value,H,L,R)).
put_assoc_(<, Key, Value, K, V, _, L0, R, Assoc) :- put_assoc_(L0, Key, Value, L), balance_(K, V, L, R, Assoc).
put_assoc_(>, Key, Value, K, V, _, L, R0, Assoc) :- put_assoc_(R0, Key, Value, R), balance_(K, V, L, R, Assoc).

height_(t, 0).
height_(t(_,_,H,_,_), H).
node_(K, V, L, R, t(K,V,H,L,R)) :- height_(L, HL), height_(R, HR), H is max(HL, HR) + 1.
balance_(K, V, L, R, T) :-
    height_(L, HL), height_(R, HR), Difference is HL - HR,
    (   Difference > 1 -> rotate_right_(L, K, V, R, T)
    ;   Difference < -1 -> rotate_left_(R, K, V, L, T)
    ;   node_(K, V, L, R, T)
    ).
rotate_right_(t(LK,LV,_,LL,LR), K, V, R, T) :-
    height_(LL, HLL), height_(LR, HLR),
    (   HLL >= HLR
    ->  node_(K, V, LR, R, Right), node_(LK, LV, LL, Right, T)
    ;   LR = t(MK,MV,_,ML,MR), node_(LK, LV, LL, ML, Left), node_(K, V, MR, R, Right), node_(MK, MV, Left, Right, T)
    ).
rotate_left_(t(RK,RV,_,RL,RR), K, V, L, T) :-
    height_(RL, HRL), height_(RR, HRR),
    (   HRR >= HRL
    ->  node_(K, V, L, RL, Left), node_(RK, RV, Left, RR, T)
    ;   RL = t(MK,MV,_,ML,MR), node_(K, V, L, ML, Left), node_(RK, RV, MR, RR, Right), node_(MK, MV, Left, Right, T)
    ).

del_min_assoc(t(K,V,_,t,R), K, V, R) :- !.
del_min_assoc(t(K,V,_,L0,R), Key, Value, Assoc) :- del_min_assoc(L0, Key, Value, L), balance_(K, V, L, R, Assoc).
del_max_assoc(t(K,V,_,L,t), K, V, L) :- !.
del_max_assoc(t(K,V,_,L,R0), Key, Value, Assoc) :- del_max_assoc(R0, Key, Value, R), balance_(K, V, L, R, Assoc).
del_assoc(Key, t(K,V,_,L,R), Value, Assoc) :- compare(Order, Key, K), del_assoc_(Order, Key, K, V, L, R, Value, Assoc).
del_assoc_(<, Key, K, V, L0, R, Value, Assoc) :- del_assoc(Key, L0, Value, L), balance_(K, V, L, R, Assoc).
del_assoc_(>, Key, K, V, L, R0, Value, Assoc) :- del_assoc(Key, R0, Value, R), balance_(K, V, L, R, Assoc).
del_assoc_(=, _, _, V, L, R, V, Assoc) :-
    (   R == t -> Assoc = L
    ;   del_min_assoc(R, K1, V1, R1), balance_(K1, V1, L, R1, Assoc)
    ).

list_to_assoc(List, Assoc) :- must_be(list, List), list_to_assoc_(List, t, Assoc, List).
list_to_assoc_([], Assoc, Assoc, _).
list_to_assoc_([Pair|Ps], Assoc0, Assoc, List) :-
    must_be(pair, Pair), Pair = K-V,
    (   get_assoc(K, Assoc0, _) -> throw(error(domain_error(unique_key_pairs, List), _)) ; true ),
    put_assoc(K, Assoc0, V, Assoc1),
    list_to_assoc_(Ps, Assoc1, Assoc, List).
ord_list_to_assoc(List, Assoc) :- list_to_assoc(List, Assoc).

assoc_to_list(Assoc, List) :- assoc_to_list_(Assoc, List, []).
assoc_to_list_(t, List, List).
assoc_to_list_(t(K,V,_,L,R), List, Rest) :- assoc_to_list_(L, List, [K-V|More]), assoc_to_list_(R, More, Rest).
assoc_to_keys(Assoc, Keys) :- assoc_to_list(Assoc, List), pairs_keys(List, Keys).
assoc_to_values(Assoc, Values) :- assoc_to_list(Assoc, List), pairs_values(List, Values).

gen_assoc(Key, Assoc, Value) :- ( ground(Key) -> get_assoc(Key, Assoc, Value) ; gen_assoc_(Assoc, Key, Value) ).
gen_assoc_(t(_,_,_,L,_), Key, Value) :- gen_assoc_(L, Key, Value).
gen_assoc_(t(K,V,_,_,_), K, V).
gen_assoc_(t(_,_,_,_,R), Key, Value) :- gen_assoc_(R, Key, Value).

min_assoc(t(K,V,_,L,_), Key, Value) :- ( L == t -> Key = K, Value = V ; min_assoc(L, Key, Value) ).
max_assoc(t(K,V,_,_,R), Key, Value) :- ( R == t -> Key = K, Value = V ; max_assoc(R, Key, Value) ).

map_assoc(G, Assoc) :- map_assoc_(Assoc, G).
map_assoc_(t, _).
map_assoc_(t(_,V,_,L,R), G) :- map_assoc_(L, G), call(G, V), map_assoc_(R, G).
map_assoc(G, Assoc0, Assoc) :- map_assoc_(Assoc0, G, Assoc).
map_assoc_(t, _, t).
map_assoc_(t(K,V,H,L0,R0), G, t(K,W,H,L,R)) :- map_assoc_(L0, G, L), call(G, V, W), map_assoc_(R0, G, R).

is_assoc(Assoc) :- nonvar(Assoc), is_assoc_(Assoc).
is_assoc_(t).
is_assoc_(t(_,_,H,L,R)) :- integer(H), is_assoc(L), is_assoc(R).

% ---- All solutions ----

findall(Template, Goal, List, Tail) :- findall(Template, Goal, Found), append(Found, Tail, List).

aggregate_all(count, Goal, Count) :- !, '$counter'(C), aggregate_count_(C, Goal), '$counted'(C, Count).
aggregate_all(Spec, Goal, Result) :-
    aggregate_template_(Spec, Template),
    findall(Template, Goal, Rows),
    aggregate_finish_(Spec, Rows, Result).
aggregate_count_(C, Goal) :- call(Goal), '$count'(C, _), fail.
aggregate_count_(_, _).

aggregate_all(Spec, Discriminator, Goal, Result) :-
    aggregate_template_(Spec, Template),
    findall(Discriminator-Template, Goal, Pairs),
    sort(Pairs, Distinct),
    pairs_values(Distinct, Rows),
    aggregate_finish_(Spec, Rows, Result).

% Like aggregate_all/3, but with an answer for each binding of the free variables of the goal, as bagof/3 has.
aggregate(Spec, Goal, Result) :-
    aggregate_template_(Spec, Template),
    bagof(Template, Goal, Rows),
    aggregate_finish_(Spec, Rows, Result).
aggregate(Spec, Discriminator, Goal, Result) :-
    aggregate_template_(Spec, Template),
    setof(Discriminator-Template, Goal, Pairs),
    pairs_values(Pairs, Rows),
    aggregate_finish_(Spec, Rows, Result).

% What to collect for each solution, and what to make of all of them.
aggregate_template_(Spec, _) :- var(Spec), !, throw(error(instantiation_error, _)).
aggregate_template_(count, 1) :- !.
aggregate_template_(sum(X), X) :- !.
aggregate_template_(max(X), X) :- !.
aggregate_template_(min(X), X) :- !.
aggregate_template_(max(X,W), X-W) :- !.
aggregate_template_(min(X,W), X-W) :- !.
aggregate_template_(bag(X), X) :- !.
aggregate_template_(set(X), X) :- !.
aggregate_template_(Spec, Templates) :- compound(Spec), !, Spec =.. [_|Specs], aggregate_templates_(Specs, Templates).
aggregate_template_(Spec, _) :- throw(error(domain_error(aggregate_spec, Spec), _)).
aggregate_templates_([], []).
aggregate_templates_([S|Ss], [T|Ts]) :- aggregate_template_(S, T), aggregate_templates_(Ss, Ts).

aggregate_finish_(count, Rows, N) :- !, length(Rows, N).
aggregate_finish_(sum(_), Rows, S) :- !, sum_list(Rows, S).
aggregate_finish_(max(_), Rows, Max) :- !, '$best_first'(max, Rows, _-Max).
aggregate_finish_(min(_), Rows, Min) :- !, '$best_first'(min, Rows, _-Min).
aggregate_finish_(max(_,_), Rows, max(Max,W)) :- !, pairs_keys_values(Rows, Keys, Ws), '$best_first'(max, Keys, I-Max), nth0(I, Ws, W0), !, W = W0.
aggregate_finish_(min(_,_), Rows, min(Min,W)) :- !, pairs_keys_values(Rows, Keys, Ws), '$best_first'(min, Keys, I-Min), nth0(I, Ws, W0), !, W = W0.
aggregate_finish_(bag(_), Rows, Rows) :- !.
aggregate_finish_(set(_), Rows, Set) :- !, sort(Rows, Set).
aggregate_finish_(Spec, Rows, Result) :- Spec =.. [Name|Specs], aggregate_columns_(Specs, Rows, Results), Result =.. [Name|Results].
aggregate_columns_([], _, []).
aggregate_columns_([S|Ss], Rows, [R|Rs]) :- first_column_(Rows, Column, Rest), aggregate_finish_(S, Column, R), aggregate_columns_(Ss, Rest, Rs).
first_column_([], [], []).
first_column_([[X|Xs]|Rows], [X|Column], [Xs|Rest]) :- first_column_(Rows, Column, Rest).

% ---- Taking some of the solutions ----

limit(Count, Goal) :- Count == infinite, !, call(Goal).
limit(Count, Goal) :- must_be(integer, Count), Count > 0, '$counter'(C), call(Goal), '$count'(C, N), ( N =:= Count -> ! ; true ).

offset(Count, Goal) :- must_be(nonneg, Count), '$counter'(C), call(Goal), '$count'(C, N), N > Count.

call_nth(Goal, Nth) :- var(Nth), !, '$counter'(C), call(Goal), '$count'(C, Nth).
call_nth(Goal, Nth) :- must_be(positive_integer, Nth), '$counter'(C), call(Goal), '$count'(C, N), N =:= Nth, !.

distinct(Goal) :- distinct(Goal, Goal).
distinct(Witness, Goal) :- '$counter'(C), call(Goal), '$first_time'(C, Witness).

order_by(Specs, Goal) :-
    must_be(list, Specs),
    order_keys_(Specs, Keys, Orders),
    term_variables(Goal, Variables),
    findall(Keys-Variables, Goal, Rows0),
    order_rows_(Orders, 1, Rows0, Rows),
    member(_-Variables, Rows).
order_keys_([], [], []).
order_keys_([Spec|Specs], [Key|Keys], [Order|Orders]) :-
    (   nonvar(Spec), order_key_(Spec, Key, Order) -> true ; throw(error(domain_error(order_specifier, Spec), _)) ),
    order_keys_(Specs, Keys, Orders).
order_key_(asc(Key), Key, @=<).
order_key_(desc(Key), Key, @>=).
% The sort is stable, so the last key goes first.
order_rows_([], _, Rows, Rows).
order_rows_([Order|Orders], I, Rows0, Rows) :-
    J is I + 1, order_rows_(Orders, J, Rows0, Rows1),
    with_key_(Rows1, I, Keyed), sort(1, Order, Keyed, Sorted), pairs_values(Sorted, Rows).
with_key_([], _, []).
with_key_([Keys-Vs|Rows], I, [Key-(Keys-Vs)|Keyed]) :- nth1(I, Keys, Key), !, with_key_(Rows, I, Keyed).

% ---- Goals that wait for a variable ----
%
% An attribute of a variable holds what waits for it: for freeze the goal, and for dif and when a list of dif(X, Y) or of when(Condition, Goal, Done).
% attr_hook_/3 is asked when the variable is bound, with the attribute and with what it is bound to.

freeze(V, Goal) :- var(V), !, freeze_(V, Goal).
freeze(_, Goal) :- call(Goal).
freeze_(V, Goal) :- ( get_attr(V, freeze, Goal0) -> put_attr(V, freeze, (Goal0, Goal)) ; put_attr(V, freeze, Goal) ).

dif(X, Y) :- dif_(X, Y, dif(X, Y)).
% While the two could still become equal, one of the bindings that this would take is watched. Without that one they are different.
dif_(X, Y, Dif) :-
    (   unifiable(X, Y, Unifier)
    ->  Unifier = [A = B|_], watch_(A, dif, Dif), ( var(B) -> watch_(B, dif, Dif) ; true )
    ;   true
    ).

when(Condition, Goal) :- when_check_(Condition), when_(Condition, Goal, when(Condition, Goal, _)).
when_(Condition, Goal, When) :-
    when_waits_(Condition, Vs),
    (   Vs == [] -> arg(3, When, done), call(Goal)
    ;   when_watch_(Vs, When)
    ).
when_watch_([], _).
when_watch_([V|Vs], When) :- watch_(V, when, When), when_watch_(Vs, When).

when_check_(C) :- var(C), !, throw(error(instantiation_error, _)).
when_check_(nonvar(_)) :- !.
when_check_(ground(_)) :- !.
when_check_(?=(_, _)) :- !.
when_check_((A, B)) :- !, when_check_(A), when_check_(B).
when_check_((A ; B)) :- !, when_check_(A), when_check_(B).
when_check_(C) :- throw(error(domain_error(when_condition, C), _)).

% The variables of which one has to be bound before the condition can hold. None when it holds.
when_waits_(nonvar(X), Vs) :- ( nonvar(X) -> Vs = [] ; Vs = [X] ).
when_waits_(ground(X), Vs) :- ( nonground(X, V) -> Vs = [V] ; Vs = [] ).
when_waits_(?=(X, Y), Vs) :- ( unifiable(X, Y, [A = B|_]) -> ( var(B) -> Vs = [A, B] ; Vs = [A] ) ; Vs = [] ).
when_waits_((A, B), Vs) :- when_waits_(A, Vs0), ( Vs0 == [] -> when_waits_(B, Vs) ; Vs = Vs0 ).
when_waits_((A ; B), Vs) :-
    when_waits_(A, As),
    (   As == [] -> Vs = []
    ;   when_waits_(B, Bs), ( Bs == [] -> Vs = [] ; append(As, Bs, Vs) )
    ).

watch_(V, Kind, Item) :-
    (   get_attr(V, Kind, Items) -> ( watched_(Items, Item) -> true ; put_attr(V, Kind, [Item|Items]) )
    ;   put_attr(V, Kind, [Item])
    ).
watched_([I|Is], Item) :- ( same_term(I, Item) -> true ; watched_(Is, Item) ).

attr_hook_(freeze, Goal, Y) :- ( var(Y) -> freeze_(Y, Goal) ; call(Goal) ).
attr_hook_(dif, Difs, _) :- dif_again_(Difs).
attr_hook_(when, Whens, _) :- reverse(Whens, Oldest), when_again_(Oldest).
dif_again_([]).
dif_again_([Dif|Difs]) :- Dif = dif(X, Y), dif_(X, Y, Dif), dif_again_(Difs).
when_again_([]).
when_again_([When|Whens]) :- When = when(Condition, Goal, Done), ( nonvar(Done) -> true ; when_(Condition, Goal, When) ), when_again_(Whens).

% ---- Checking arguments ----

must_be(Type, X) :- ( nonvar(Type), has_type_(Type, X) -> true ; is_not_(Type, X) ).

is_of_type(Type, X) :- nonvar(Type), has_type_(Type, X), !.

is_not_(Type, _) :- var(Type), !, throw(error(instantiation_error, _)).
is_not_(Type, _) :- \+ known_type_(Type), !, throw(error(existence_error(type, Type), _)).
is_not_(_, X) :- var(X), !, throw(error(instantiation_error, _)).
is_not_(Type, X) :- memberchk(Type, [list, proper_list, list(_), list_of(_)]), is_partial_(X), !, throw(error(instantiation_error, _)).
is_not_(list(Of), X) :- !, is_not_list_(X, Of).
is_not_(list_of(Of), X) :- !, is_not_list_(X, Of).
is_not_(var, X) :- !, throw(error(uninstantiation_error(X), _)).
is_not_(oneof(L), X) :- !, throw(error(domain_error(oneof(L), X), _)).
is_not_(between(L,U), X) :- !,
    (   integer(L), integer(U), \+ integer(X) -> throw(error(type_error(integer, X), _))
    ;   \+ number(X) -> throw(error(type_error(number, X), _))
    ;   throw(error(domain_error(between(L,U), X), _))
    ).
is_not_(Type, X) :- memberchk(Type, [nonneg, positive_integer, negative_integer]), !,
    ( integer(X) -> throw(error(domain_error(Type, X), _)) ; throw(error(type_error(integer, X), _)) ).
is_not_(cyclic, X) :- !, throw(error(domain_error(cyclic_term, X), _)).
is_not_(acyclic, X) :- !, throw(error(domain_error(acyclic_term, X), _)).
is_not_(order, X) :- atom(X), !, throw(error(domain_error(order, X), _)).
is_not_(Type, X) :- throw(error(type_error(Type, X), _)).
is_partial_(X) :- var(X), !.
is_partial_([_|X]) :- is_partial_(X).
is_not_list_(X, _) :- \+ is_list(X), !, throw(error(type_error(list, X), _)).
is_not_list_(X, Of) :- member(E, X), must_be(Of, E), fail.

known_type_(Type) :- memberchk(Type, [any, atom, atomic, callable, char, chars, code, codes, text, compound, constant, float, integer, nonneg,
    positive_integer, negative_integer, nonvar, number, list, proper_list, list_or_partial, list_or_partial_list, symbol, var, rational, string, boolean, bool, order, pair, cyclic, acyclic]), !.
known_type_(oneof(_)).
known_type_(between(_,_)).
known_type_(list(_)).
known_type_(list_of(_)).

has_type_(any, _).
has_type_(atom, X) :- atom(X).
has_type_(symbol, X) :- atom(X).
has_type_(atomic, X) :- atomic(X).
has_type_(constant, X) :- atomic(X).
has_type_(callable, X) :- callable(X).
has_type_(compound, X) :- compound(X).
has_type_(string, X) :- string(X).
has_type_(var, X) :- var(X).
has_type_(nonvar, X) :- nonvar(X).
has_type_(number, X) :- number(X).
has_type_(integer, X) :- integer(X).
has_type_(rational, X) :- rational(X).
has_type_(float, X) :- float(X).
has_type_(nonneg, X) :- integer(X), X >= 0.
has_type_(positive_integer, X) :- integer(X), X >= 1.
has_type_(negative_integer, X) :- integer(X), X < 0.
has_type_(between(L,U), X) :- ( integer(L), integer(U) -> integer(X) ; number(X) ), X >= L, X =< U.
has_type_(oneof(L), X) :- nonvar(X), memberchk(X, L).
has_type_(boolean, X) :- ( X == true ; X == false ), !.
has_type_(bool, X) :- ( X == true ; X == false ), !.
has_type_(order, X) :- ( X == (<) ; X == (=) ; X == (>) ), !.
has_type_(pair, X) :- nonvar(X), X = _-_.
has_type_(char, X) :- atom(X), atom_length(X, 1).
has_type_(code, X) :- integer(X), X >= 0, X =< 0x10ffff.
has_type_(chars, X) :- is_list(X), \+ ( member(E, X), \+ has_type_(char, E) ).
has_type_(codes, X) :- is_list(X), \+ ( member(E, X), \+ has_type_(code, E) ).
has_type_(text, X) :- ( atomic(X) ; has_type_(chars, X) ; has_type_(codes, X) ), !.
has_type_(list, X) :- is_list(X).
has_type_(proper_list, X) :- is_list(X).
has_type_(list_or_partial, X) :- ( var(X) ; X = [_|_] ; X == [] ), !.
has_type_(list_or_partial_list, X) :- has_type_(list_or_partial, X).
has_type_(list(Of), X) :- is_list(X), \+ ( member(E, X), \+ is_of_type(Of, E) ).
has_type_(list_of(Of), X) :- has_type_(list(Of), X).
has_type_(acyclic, X) :- acyclic_term(X).
has_type_(cyclic, X) :- cyclic_term(X).

type_error(Type, X) :- throw(error(type_error(Type, X), _)).
domain_error(Domain, X) :- throw(error(domain_error(Domain, X), _)).
existence_error(Kind, X) :- throw(error(existence_error(Kind, X), _)).
permission_error(Action, Type, X) :- throw(error(permission_error(Action, Type, X), _)).
instantiation_error(_) :- throw(error(instantiation_error, _)).
resource_error(Resource) :- throw(error(resource_error(Resource), _)).

assertion(Goal) :- \+ \+ catch(Goal, _, fail), !.
assertion(Goal) :- throw(assertion_failed(Goal)).

debug(_, _, _).
debug(_).
nodebug(_).

% ---- Options: lists of Name(Value) or Name = Value ----

option(Option, Options) :- functor(Option, Name, 1), arg(1, Option, Value), option_(Options, Name, Value0), !, Value = Value0.
option(Option, Options, Default) :- functor(Option, Name, 1), arg(1, Option, Value), ( option_(Options, Name, Value0) -> Value = Value0 ; Value = Default ).
option_([O|Os], Name, Value) :- ( option_value_(O, Name, Value0) -> Value = Value0 ; option_(Os, Name, Value) ).
option_value_(O, Name, Value) :- compound(O), ( O = (Name0 = Value0) -> Name0 == Name, Value = Value0 ; functor(O, Name, 1), arg(1, O, Value) ).

select_option(Option, Options, Rest) :- functor(Option, Name, 1), arg(1, Option, Value), select_option_(Options, Name, Value0, Rest0), !, Value = Value0, Rest = Rest0.
select_option(Option, Options, Rest, Default) :-
    functor(Option, Name, 1), arg(1, Option, Value),
    (   select_option_(Options, Name, Value0, Rest0) -> Value = Value0, Rest = Rest0 ; Value = Default, Rest = Options ).
select_option_([O|Os], Name, Value, Rest) :- ( option_value_(O, Name, Value0) -> Value = Value0, Rest = Os ; Rest = [O|Rest1], select_option_(Os, Name, Value, Rest1) ).

merge_options(New, Old, Merged) :- merge_options_(Old, New, Kept), append(New, Kept, All), sort(All, Merged).
merge_options_([], _, []).
merge_options_([O|Os], New, Kept) :-
    ( O = (Name = _) -> true ; functor(O, Name, 1) ),
    ( option_(New, Name, _) -> Kept = Rest ; Kept = [O|Rest] ),
    merge_options_(Os, New, Rest).
