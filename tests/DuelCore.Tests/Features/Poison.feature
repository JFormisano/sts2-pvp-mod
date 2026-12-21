Feature: Poison
  Poison ticks at the start of each turn as in the base game: HP loss that ignores block,
  then the stack drops by 1.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Poison applied this turn does not tick this turn
    Given Alice plays Deadly Poison on Bob
    When both players end turn
    Then Bob has 80 HP
    And Bob has 5 Poison

  Scenario: Poison ticks at the start of the next turn
    Given Alice plays Deadly Poison on Bob
    When both players end turn
    And the next turn starts
    Then Bob has 75 HP
    And Bob has 4 Poison

  Scenario: Poison ignores block
    Given Alice plays Deadly Poison on Bob
    And Bob plays Defend on himself
    When both players end turn
    And the next turn starts
    Then Bob has 75 HP

  Scenario: Poison can kill at the start of a turn
    Given Bob has 5 HP
    And Alice plays Deadly Poison on Bob
    When both players end turn
    And the next turn starts
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Poison stacks decrease each tick down to zero
    Given Alice plays Deadly Poison on Bob
    When both players end turn
    And 5 more turns start
    Then Bob has 65 HP
    And Bob has 0 Poison
