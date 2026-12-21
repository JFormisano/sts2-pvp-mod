Feature: Now-or-later effects
  Effects on the board are queued and calculated when they resolve.
  (Effects on your own hand, deck and energy are applied by the game at play time and are covered by the
  NowLaterClassification unit tests, because the engine never sees them.)

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Queued damage is not applied during planning
    Given Alice plays Strike on Bob
    Then Bob still has 80 HP

  Scenario: Queued block is not applied during planning
    Given Alice plays Defend on herself
    Then Alice has 0 block

  Scenario: Queued numbers are calculated at resolution - Inflame then Strike
    Given Alice plays Inflame on herself
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 72 HP

  Scenario: Body Slam uses the block gained this turn
    Given Alice plays Body Slam on Bob
    And Alice plays Defend on herself
    And Alice plays Defend on herself
    When both players end turn
    Then Bob has 70 HP

  Scenario: Body Slam with no block deals no damage
    Given Alice plays Body Slam on Bob
    When both players end turn
    Then Bob has 80 HP

  Scenario: Offering costs HP at resolution, not at play time
    Given Alice plays Offering
    Then Alice has 80 HP
    When both players end turn
    Then Alice has 74 HP
