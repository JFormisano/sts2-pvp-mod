Feature: Osty
  Osty can be targeted. Osty soaks damage for the Necrobinder as in the base game.
  Area attacks hit both the Necrobinder and Osty.

  Background:
    Given a duel between Alice the Necrobinder and Bob, each with 80 max HP
    And Alice has Osty with 20 HP

  Scenario: Attacking Osty directly damages only Osty
    Given Bob plays Strike on Osty
    When both players end turn
    Then Osty has 14 HP
    And Alice has 80 HP

  Scenario: Unblocked damage aimed at Alice is soaked by Osty
    Given Bob plays Strike on Alice
    When both players end turn
    Then Osty has 14 HP
    And Alice has 80 HP

  Scenario: Block on Alice is spent before Osty soaks
    Given Alice plays Defend on herself
    And Bob plays Strike on Alice
    When both players end turn
    Then Osty has 19 HP
    And Alice has 80 HP

  Scenario: Area attack hits Osty directly and Alice's share is soaked by Osty too
    Given Bob plays an area attack for 5 damage on Alice's side
    When both players end turn
    Then Osty has 10 HP
    And Alice has 80 HP

  Scenario: Area attack - Alice's block is spent before her share is redirected
    Given Alice plays Defend on herself
    And Bob plays an area attack for 5 damage on Alice's side
    When both players end turn
    Then Osty has 15 HP
    And Alice has 80 HP

  Scenario: Area attack that kills Osty does not spill over to Alice
    Given Osty has 6 HP
    And Bob plays an area attack for 5 damage on Alice's side
    When both players end turn
    Then Osty is dead
    And Alice has 80 HP

  Scenario: Osty cannot soak damage that Alice's block already absorbed fully
    Given Alice plays Defend on herself
    And Alice plays Defend on herself
    And Bob plays Strike on Alice
    When both players end turn
    Then Osty has 20 HP
    And Alice has 80 HP

  Scenario: Osty dies and later damage reaches Alice (overflow past Osty carries through)
    Given Osty has 4 HP
    And Bob plays Strike on Alice
    And Bob plays Strike on Alice
    When both players end turn
    Then Osty is dead
    And Alice has 72 HP
