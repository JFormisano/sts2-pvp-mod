Feature: Unresponsive opponent
  If the opponent never ends their turn, the waiting player is told once the timer plus a grace period has passed,
  so the game can decide what to do (for example forfeit).

  Scenario: An opponent who never ends turn is reported unresponsive
    Given a duel where the connection never times out
    And the host ended turn playing "Strike"
    When 140 seconds pass with only the host running
    Then the host is told the opponent is unresponsive on turn 1
