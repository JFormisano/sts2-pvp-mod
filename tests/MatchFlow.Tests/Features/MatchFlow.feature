Feature: Full match flow
  Alice hosts and Bob joins. Both play each act on the same seed and duel after every act boss.

  Background:
    Given Alice and Bob start a match

  Scenario: The faster player waits at the act boss
    When Alice beats the act 1 boss
    Then Alice is waiting at the boss
    And Bob is still on the run
    When Bob beats the act 1 boss
    Then both are duelling

  Scenario: Every duel starts at full max HP
    Given Alice has 7 of 90 HP
    And Bob has 33 of 70 HP
    When both beat the act 1 boss
    Then the duel HP is 90 for Alice and 70 for Bob
    When Alice wins the duel
    Then Alice has 7 of 90 HP on the run

  Scenario Outline: An early duel win pays a reward
    Given the duels of acts before <act> were drawn
    When both beat the act <act> boss
    And <winner> wins the duel
    Then only <winner> has an act <act> reward
    And the match is still on

    Examples:
      | act | winner |
      | 1   | Alice  |
      | 2   | Bob    |

  Scenario: An early draw pays nothing
    When both beat the act 1 boss
    And the duel is drawn
    Then nobody has a reward
    And the match is still on

  Scenario: The act 3 duel decides the match
    Given Bob won the duels of acts 1 and 2
    When both beat the act 3 boss
    And Alice wins the duel
    Then Alice wins the match by the final duel

  Scenario Outline: A drawn act 3 duel is settled by one tiebreaker turn
    Given the duels of acts before 3 were drawn
    When both beat the act 3 boss
    And the duel is drawn
    Then both are in the tiebreaker
    When Alice deals <alice> and Bob deals <bob>
    Then <ending> by the tiebreaker

    Examples:
      | alice | bob | ending                 |
      | 30    | 12  | Alice wins the match   |
      | 12    | 30  | Bob wins the match     |
      | 12    | 12  | the match is a draw    |

  Scenario: The survivor passes the dead player's floor
    Given Alice is on act 1 floor 4
    When Bob dies on act 1 floor 9
    Then the match is still on
    When Alice reaches act 1 floor 9
    Then the match is still on
    When Alice reaches act 1 floor 10
    Then Alice wins the match by death

  Scenario: The survivor dies before the other player's floor
    When Bob dies on act 1 floor 9
    And Alice dies on act 1 floor 6
    Then Bob wins the match by death

  Scenario: Both die on the same floor
    When Bob dies on act 1 floor 9
    And Alice dies on act 1 floor 9
    Then the match is a draw by death

  Scenario: An opponent who dies behind you hands you the match
    Given Alice is on act 1 floor 12
    When Bob dies on act 1 floor 5
    Then Alice wins the match by death

  Scenario: Leaving in the middle of a duel forfeits
    When both beat the act 1 boss
    And Bob quits
    Then Alice is told Alice won by forfeit
