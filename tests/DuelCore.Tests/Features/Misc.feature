Feature: Special cases
  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Cards that read intent treat the opponent as attacking
    # Spot Weakness: if the target intends to attack, gain 3 Strength. Bob plays nothing.
    Given Alice plays Spot Weakness on Bob
    When both players end turn
    Then Alice has Strength 3

  Scenario: A potion's effect takes its place in the chain at the moment it was used
    Given Alice plays Strike on Bob
    And Alice uses Fire Potion on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # 6 + 20 + 6
    Then Bob has 48 HP

  Scenario: A Vulnerable potion boosts only later hits
    Given Alice plays Strike on Bob
    And Alice uses Vulnerable Potion on Bob
    And Alice plays Strike on Bob
    When both players end turn
    # 6 + (6 x1.5 = 9)
    Then Bob has 65 HP

  Scenario: Strength lowers and increases damage
    Given Alice plays Inflame on herself
    And Alice plays Inflame on herself
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 70 HP

  Scenario: Damage never goes below zero
    Given Alice has Strength -10
    And Alice plays Strike on Bob
    When both players end turn
    Then Bob has 80 HP

  Scenario: Same inputs always give the same state hash
    Given Alice plays Strike on Bob
    And Bob plays Defend on himself
    When both players end turn
    Then replaying the same plays on a fresh duel gives the same state hash

  Scenario: Different plays give a different state hash
    Given Alice plays Strike on Bob
    When both players end turn
    Then replaying different plays on a fresh duel gives a different state hash
