Feature: Turn timer
  Planning is limited to 120 seconds. When time runs out the player's turn ends
  automatically and the plays made so far count.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario: The clock does not run while the keyboard is being handed over
    Given Alice takes the keyboard
    And Alice ends her turn
    When 500 seconds pass
    Then the screen is Handoff
    When Bob takes the keyboard
    Then 120 seconds are left on the clock

  Scenario: Almost out of time changes nothing
    Given Alice takes the keyboard
    When 119 seconds pass
    Then the screen is Planning
    And the keyboard is with Alice

  Scenario: Timeout ends Alice's turn and keeps her plays
    Given Alice holds Strike, Strike
    And Alice takes the keyboard
    And Alice plays Strike
    When 120 seconds pass
    Then the screen is Handoff
    And the keyboard is with Bob
    When Bob takes the keyboard
    And Bob ends his turn
    Then Bob has 74 HP

  Scenario: Both players time out with nothing played
    Given Alice takes the keyboard
    And 120 seconds pass
    And Bob takes the keyboard
    When 120 seconds pass
    Then it is turn 2
    And the duel is still going
    And Alice has 80 HP
    And Bob has 80 HP
