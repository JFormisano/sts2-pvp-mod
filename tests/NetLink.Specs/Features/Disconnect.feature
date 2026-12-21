Feature: Disconnects
  When a player's connection drops, the other player is told and nothing is left half done.

  Background:
    Given a running match
    And both players are in a duel at turn 1

  Scenario: Opponent quits mid-planning
    Given the host ended turn playing "Strike"
    When the client quits
    Then the host is told the opponent left
    And the host never saw any plays

  Scenario: Connection silently dies
    When the client's messages stop arriving for 25 seconds
    Then the host is disconnected with a timeout
