Feature: Hidden planning on one screen
  Two players share one keyboard. Each plans in turn and the other must not see
  their hand or their plays. Resolution only starts once both have ended their turn.

  Background:
    Given a same-screen duel between Alice the Ironclad and Bob the Silent, each with 80 max HP

  Scenario: The duel opens on Alice's planning screen
    Then the screen is Planning
    And the keyboard is with Alice
    And Alice has 5 cards in hand
    And Alice has 3 energy

  Scenario: Bob sees nothing of what Alice planned
    Given Alice holds Strike, Bash
    And Alice takes the keyboard
    And Alice plays Strike, Bash
    When Alice ends her turn
    Then the screen is Handoff
    And the keyboard is with Bob
    And Alice sees no hand and no queued plays
    And Bob sees no hand and no queued plays
    When Bob takes the keyboard
    Then Bob sees none of the other player's plays
    And Bob has 80 HP
    And Bob has no Vulnerable
    And Bob's preview shows himself at 80 HP

  Scenario: Bob cannot play while Alice is planning
    Given Bob holds Strike
    And Alice takes the keyboard
    When Bob tries to play Strike
    Then the play is refused

  Scenario: Alice cannot play after she ended her turn
    Given Alice holds Strike, Strike
    And Alice takes the keyboard
    And Alice plays Strike
    And Alice ends her turn
    When Alice tries to play Strike
    Then the play is refused

  Scenario: The keyboard cover comes back before Alice plans the next turn
    When the turn is played out: Alice plays Strike and Bob plays Defend
    Then the screen is Handoff
    And the keyboard is with Alice
    And Alice sees no hand and no queued plays
    And Bob sees no hand and no queued plays

  Scenario: Nothing resolves until both players have ended their turn
    Given Alice holds Strike
    And Alice takes the keyboard
    And Alice plays Strike
    When Alice ends her turn
    Then Bob has 80 HP
    And it is turn 1
