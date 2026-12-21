Feature: Card interactions in a duel
  Player-facing card behaviour under the agreed rules: own-hand effects are immediate,
  board effects wait for both players to end turn, and the board resolves in a fixed order.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Strength from a power applies to an attack played earlier the same turn
    When Alice plays "Heavy Blade" then "Inflame"
    And both players end turn
    Then Bob has 60 HP

  Scenario: Body Slam counts all block gained this turn
    When Alice plays "Defend" then "Defend" then "Body Slam"
    And both players end turn
    Then Bob has 70 HP
    And Alice has 10 block

  Scenario: Bash before Strike benefits from Vulnerable
    When Alice plays "Bash" then "Strike"
    And both players end turn
    Then Bob has 63 HP

  Scenario: Poison does not tick on the turn it is applied
    When Alice plays "Deadly Poison"
    And both players end turn
    Then Bob has 80 HP
    And Bob has 5 Poison

  Scenario: Poison ticks at the next turn start and ignores block
    When Alice plays "Deadly Poison"
    And Bob plays "Defend"
    And both players end turn
    And the next turn starts
    Then Bob has 75 HP

  Scenario: Weak applied this turn only weakens next turn
    When Alice plays "Neutralize"
    And Bob plays "Strike"
    And both players end turn
    Then Alice has 74 HP
    When the next turn starts
    And Bob plays "Strike"
    And both players end turn
    Then Alice has 70 HP

  Scenario: Doom kills at end of turn even through block
    Given Bob has 11 HP
    When Alice plays "Doom 11 (test)"
    And Bob plays "Defend"
    And both players end turn
    Then Alice wins

  Scenario: Mutual Doom is a draw
    Given Alice has 11 HP
    And Bob has 11 HP
    When Alice plays "Doom 11 (test)"
    And Bob plays "Doom 11 (test)"
    And both players end turn
    Then the duel is a draw

  Scenario: A potion sits in the attack chain where it was used
    When Alice plays "Fear Potion" then "Strike"
    And both players end turn
    Then Bob has 71 HP

  Scenario: Draw and energy potions do not touch the board
    When Alice plays "Swift Potion" then "Energy Potion"
    And both players end turn
    Then Bob has 80 HP
    And Alice has 80 HP
