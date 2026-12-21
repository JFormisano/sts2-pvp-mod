Feature: Preview opponent
  Each player gets a preview copy of the opponent that applies only their own queued plays.
  It never reveals what the real opponent planned.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario: Each preview contains only its owner's plays
    Given Alice holds Strike
    And Bob holds Strike, Defend
    And Alice takes the keyboard
    And Alice plays Strike
    And Alice ends her turn
    And Bob takes the keyboard
    When Bob plays Strike, Defend
    Then Alice's preview shows the opponent at 74 HP
    And Bob's preview shows the opponent at 74 HP
    And Bob's preview shows 5 block on herself
    And Alice sees none of the other player's plays

  Scenario: The opponent always counts as intending to attack
    Given Alice takes the keyboard
    Then the opponent counts as intending to attack for both players
