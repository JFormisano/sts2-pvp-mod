Feature: Simultaneous hidden duel turns
  Both players plan at the same time. Nobody sees the other's plays until both have ended turn.

  Background:
    Given a running match
    And both players are in a duel at turn 1

  Scenario: Plays stay hidden until the other player ends turn
    When the host ends turn playing "Strike, Bash"
    Then the client cannot see any plays
    And the host is waiting for the opponent to end turn

  Scenario: Plays are revealed in play order once both end turn
    When the host ends turn playing "Inflame, Strike, Bash"
    And the client ends turn playing "Defend, Neutralize"
    Then the host sees the opponent played "Defend, Neutralize"
    And the client sees the opponent played "Inflame, Strike, Bash"

  Scenario: Both players agree on the result of a turn
    Given both players ended turn
    When both players report the state "after-turn-1"
    Then the turn is agreed by both players

  Scenario: Different results are caught as a desync
    Given both players ended turn
    When the host reports the state "A" and the client reports the state "B"
    Then both players are told the game desynced

  Scenario: Duels in later acts work after the first
    Given both players ended turn
    And both players report the state "s1"
    And both players report a draw
    When both players move on and finish act 2
    And both players begin the act 2 duel
    Then both players are planning turn 1
