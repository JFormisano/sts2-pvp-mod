Feature: Death checks and draws
  Deaths are checked once both attack chains have finished.
  A player at 0 HP still finishes their own chain, so both players can die in one turn.

  Background:
    Given a duel between Alice and Bob, each with 10 max HP

  Scenario: One player dies and the other wins
    Given Alice plays Bludgeon on Bob
    When both players end turn
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Both players die on the same turn - draw
    Given Alice plays Bludgeon on Bob
    And Bob plays Bludgeon on Alice
    When both players end turn
    Then Alice has 0 HP
    And Bob has 0 HP
    And the duel is a draw

  Scenario: A dead player's remaining chain still lands before deaths are checked
    Given Alice plays Strike on Bob
    And Alice plays Strike on Bob
    And Bob plays Bludgeon on Alice
    When both players end turn
    # Bob is dead after Alice's chain (12 >= 10) and Bob's Bludgeon still kills Alice
    Then the duel is a draw

  Scenario: Overkill damage clamps HP at 0
    Given Alice plays Strike on Bob
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Surviving on 1 HP is not death
    Given Bob has 7 HP
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 1 HP
    And the duel has no winner yet

  Scenario: Block saves a player from lethal damage
    Given Bob plays Strike on Alice
    And Bob plays Strike on Alice
    And Alice plays Defend on herself
    When both players end turn
    # 12 damage - 5 block = 7 through, Alice survives on 3
    Then Alice has 3 HP
    And the duel has no winner yet

  Scenario: Self HP loss is applied with self powers before attacks
    Given Alice plays Offering
    And Bob plays Strike on Alice
    When both players end turn
    Then Alice has 0 HP
    # Offering costs 6 HP, then Strike deals 6 - both in the same turn: 10 - 6 - 6 < 0
    And Bob wins the duel
