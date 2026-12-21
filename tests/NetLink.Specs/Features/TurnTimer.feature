Feature: Turn timer
  A duel turn lasts 120 seconds. When it runs out the turn ends with whatever was already played.

  Background:
    Given a running match
    And both players are in a duel at turn 1

  Scenario: The timer ends the turn automatically
    Given the host has already played "Strike, Defend"
    When 125 seconds pass
    Then the host's timer ran out on turn 1
    And the client sees the opponent played "Strike, Defend"

  Scenario: Nothing happens before the time is up
    When 100 seconds pass
    Then no timer has run out
    And the host has 20 seconds left
