Feature: Effects happen now or later
  Effects on your own hand, deck or energy apply as soon as the card is played.
  Effects on the board (block, powers, debuffs, damage, HP loss) are queued until resolution.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario: Offering draws and gives energy now, and costs HP later
    Given Alice holds Offering
    And Alice takes the keyboard
    When Alice plays Offering
    Then Alice has 5 energy
    And Alice has 3 cards in hand
    And Alice has 80 HP
    And Alice's preview shows herself at 74 HP

  Scenario: A Strike does not touch Bob until resolution, but Alice's preview shows it
    Given Alice holds Strike, Defend
    And Alice takes the keyboard
    When Alice plays Strike, Defend
    Then Bob has 80 HP
    And Alice has 0 block
    And Alice's preview shows the opponent at 74 HP
    And Alice's preview shows 5 block on herself

  Scenario: A card that is too expensive is refused and changes nothing
    Given Alice holds Bash
    And Alice takes the keyboard
    When Alice plays Bash
    And Alice tries to play Bash
    Then the play is refused
    And Alice has 1 energy

  Scenario: Potions cost no energy and take their place in the chain
    Given Alice holds Strike
    And Alice takes the keyboard
    When Alice plays Strike
    And Alice uses the Fire Potion
    Then the play is accepted
    And Alice has 2 energy
    And Alice's preview shows the opponent at 54 HP
