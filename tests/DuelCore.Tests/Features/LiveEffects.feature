Feature: Now-or-later effects
  Effects on your own hand, deck and energy happen when you play the card.
  Effects on the board are queued and calculated when they resolve.

  Background:
    Given a duel between Alice and Bob, each with 80 max HP

  Scenario: Draw happens immediately during planning
    Given Alice has 5 cards in hand and 10 in her draw pile
    When Alice plays Pommel Strike on Bob
    Then Alice has 5 cards in hand immediately
    And Bob still has 80 HP

  Scenario: Energy gain happens immediately during planning
    Given Alice has 3 energy
    When Alice plays Adrenaline
    Then Alice has 4 energy immediately

  Scenario: Playing a card costs energy immediately
    Given Alice has 3 energy
    When Alice plays Strike on Bob
    Then Alice has 2 energy immediately

  Scenario: A card that costs more energy than Alice has cannot be played
    Given Alice has 1 energy
    When Alice tries to play Bludgeon on Bob
    Then the play is rejected
    And Alice has 1 energy immediately

  Scenario: Queued damage is not applied during planning
    Given Alice plays Strike on Bob
    Then Bob still has 80 HP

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

  Scenario: Exhausted cards leave the hand immediately
    Given Alice has 5 cards in hand
    When Alice plays True Grit
    Then Alice has 1 card in her exhaust pile immediately
    And Alice has 3 cards in hand immediately
