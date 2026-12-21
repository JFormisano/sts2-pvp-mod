Feature: Act 3 tiebreaker
  If the Act 3 duel ends in a draw, both players go back to max HP and play a single turn with
  their whole deck in hand. More HP after it resolves wins the match. A tie is a match draw.

  Scenario: The player with more HP after the tiebreaker turn wins
    Given an Act 3 tiebreaker between Alice and Bob, each with 80 max HP
    And Alice's deck is 10 Strikes
    And Bob's deck is 5 Strikes
    When the tiebreaker turn resolves
    Then Alice has 50 HP
    And Bob has 20 HP
    And Alice wins the match

  Scenario: With nobody playing anything both players are at max HP and the match is a draw
    Given an Act 3 tiebreaker between Alice and Bob, each with 80 max HP
    When the tiebreaker turn resolves
    Then Alice has 80 HP
    And Bob has 80 HP
    And the match is a draw

  Scenario: Equal HP after the tiebreaker is a match draw
    Given an Act 3 tiebreaker between Alice and Bob, each with 80 max HP
    And Alice's deck is 5 Strikes
    And Bob's deck is 5 Strikes
    When the tiebreaker turn resolves
    Then the match is a draw

  Scenario: Both players dying in the tiebreaker is a match draw
    Given an Act 3 tiebreaker between Alice and Bob, each with 20 max HP
    And Alice's deck is 5 Strikes
    And Bob's deck is 5 Strikes
    When the tiebreaker turn resolves
    Then the match is a draw

  Scenario: Killing the opponent in the tiebreaker wins the match
    Given an Act 3 tiebreaker between Alice and Bob, each with 20 max HP
    And Alice's deck is 5 Strikes
    And Bob's deck is 1 Strike
    When the tiebreaker turn resolves
    Then Alice wins the match
