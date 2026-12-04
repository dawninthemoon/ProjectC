# Research notes

Cygames reports using analog play and collecting feedback about AI battles. The article also treats maintainability under changing cards, response time and prohibiting draw manipulation as product requirements for Shadowverse. Project C applies a comparable fairness goal by making the agent consume the seat's existing projection and separating its random stream from the match. Fair input is a testable engineering boundary here. It does not establish that the random agent feels human or makes good decisions. [Shadowverse TCG AI development case study](https://tech.cygames.co.jp/archives/2853/)

In the CEDEC follow-up, Cygames describes re-running the AI from scenario inputs and comparing the result with expected play. It also describes simple auto-battle behavior as valuable for regression testing. Project C uses fixed-seed agent reruns and an independent server command replay check. The runner additionally records prioritized response windows, the actual decision controller, caps and stalls. [Shadowverse development methods and CEDEC follow-up](https://tech.cygames.co.jp/archives/3304/)

The articles establish these development practices. They do not establish that Shadowverse uses Project C's bounded action generator, ranking contract or planned Greedy, Beam Search or ISMCTS algorithms.
