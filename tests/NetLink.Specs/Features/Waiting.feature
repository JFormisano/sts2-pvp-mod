Feature: Waiting at the act boss
  The faster player waits for the other player to beat the boss, then both go into the duel.

  Background:
    Given a running match

  Scenario: The faster player waits
    When the host beats the act 1 boss on floor 16
    Then the host is waiting for the opponent
    And the client sees that the host finished act 1

  Scenario: The duel starts when the slower player finishes
    Given the host beat the act 1 boss on floor 16
    When the client beats the act 1 boss on floor 17
    Then both players are about to duel in act 1

  Scenario: Waiting a long time does not drop the connection
    Given the host beat the act 1 boss on floor 16
    When 5 minutes pass
    Then the host is still waiting for the opponent

  Scenario: The opponent leaves while we wait
    Given the host beat the act 1 boss on floor 16
    When the client quits
    Then the host is told the opponent left

  Scenario: A death is visible to the other player
    When the client dies on act 2 floor 31
    Then the host sees the client dead on act 2 floor 31
