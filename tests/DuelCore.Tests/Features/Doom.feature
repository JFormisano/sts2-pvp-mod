Feature: Doom
  Doom kills a player at end of turn when their HP is at or below their Doom stacks.
  Block does not stop it. It is checked after the death check and after attack chains.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Doom at or above HP kills at end of turn
    Given Bob has 30 HP
    And Alice plays Doom 30 on Bob
    When both players end turn
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Doom below HP does nothing
    Given Bob has 30 HP
    And Alice plays Doom 29 on Bob
    When both players end turn
    Then Bob has 30 HP
    And Bob has 29 Doom
    And the duel has no winner yet

  Scenario: Doom exactly equal to HP kills
    Given Bob has 25 HP
    And Alice plays Doom 25 on Bob
    When both players end turn
    Then the duel has a winner

  Scenario: Block does not prevent Doom
    Given Bob has 20 HP
    And Bob plays Defend on himself
    And Bob plays Defend on himself
    And Bob plays Defend on himself
    And Alice plays Doom 20 on Bob
    When both players end turn
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Doom checks after attack chains finish this turn
    Given Bob has 30 HP
    And Alice plays Doom 20 on Bob
    And Alice plays Bludgeon on Bob
    When both players end turn
    # Bludgeon (32) already kills Bob in the death check, before the Doom step
    Then Alice wins the duel

  Scenario: Doom that lands this turn is checked this turn, after damage lowers HP
    Given Bob has 40 HP
    And Alice plays Doom 20 on Bob
    And Alice plays Strike on Bob
    And Alice plays Strike on Bob
    And Alice plays Strike on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # 40 - 24 = 16 HP remaining, Doom 20 >= 16 at end of turn
    Then Bob has 0 HP
    And Alice wins the duel

  Scenario: Both players doomed at the same time - draw
    Given Alice has 10 HP
    And Bob has 10 HP
    And Alice plays Doom 10 on Bob
    And Bob plays Doom 10 on Alice
    When both players end turn
    Then the duel is a draw

  Scenario: Doom stacks accumulate across turns
    Given Bob has 30 HP
    And Alice plays Doom 10 on Bob
    When both players end turn
    And Alice plays Doom 20 on Bob
    And both players end turn
    Then Bob has 0 HP
