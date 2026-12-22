Feature: Picking characters in the lobby
  Alice hosts and Bob joins. Each sees the other's pick, Ready locks a pick, and both games start with the same two.

  Background:
    Given Alice hosts a lobby as "IRONCLAD"

  Scenario: Both see each other's pick
    Given Bob joins the lobby as "SILENT"
    When Alice picks "DEFECT"
    And Bob picks "REGENT"
    And the lobby messages arrive
    Then Alice sees Bob as "REGENT"
    And Bob sees Alice as "DEFECT"

  Scenario: Picks made before the other player joins
    When Alice picks "DEFECT"
    And Alice picks "NECROBINDER"
    And Bob joins the lobby as "SILENT"
    Then Bob sees Alice as "NECROBINDER"

  Scenario: Both may pick the same character
    Given Bob joins the lobby as "IRONCLAD"
    When Alice readies up in the lobby
    And Bob readies up in the lobby
    And the lobby messages arrive
    Then both games start with "IRONCLAD" for Alice and "IRONCLAD" for Bob

  Scenario: Ready locks the pick
    Given Bob joins the lobby as "SILENT"
    When Bob readies up in the lobby
    And Bob picks "REGENT"
    And the lobby messages arrive
    Then Alice sees Bob as "SILENT"
    And nobody has started

  Scenario: Taking Ready back unlocks the pick
    Given Bob joins the lobby as "SILENT"
    When Bob readies up in the lobby
    And the lobby messages arrive
    And Bob takes Ready back
    And Bob picks "REGENT"
    And Bob readies up in the lobby
    And the lobby messages arrive
    And Alice readies up in the lobby
    And the lobby messages arrive
    Then both games start with "IRONCLAD" for Alice and "REGENT" for Bob

  Scenario: Ready cannot be taken back once the other player is ready
    Given Bob joins the lobby as "SILENT"
    When Bob readies up in the lobby
    And the lobby messages arrive
    And Alice readies up in the lobby
    And Alice takes Ready back
    And the lobby messages arrive
    Then both games start with "IRONCLAD" for Alice and "SILENT" for Bob

  Scenario: The guest changes pick while the host's start is on its way
    Given Bob joins the lobby as "SILENT"
    And Bob readies up in the lobby
    And the lobby messages arrive
    When Alice readies up in the lobby
    And Bob takes Ready back
    And Bob picks "REGENT"
    And Bob readies up in the lobby
    And the lobby messages arrive
    Then both games start with "IRONCLAD" for Alice and "SILENT" for Bob

  Scenario: The other player leaves before the host readies
    Given Bob joins the lobby as "SILENT"
    And Bob readies up in the lobby
    And the lobby messages arrive
    When Bob leaves the lobby
    And the lobby messages arrive
    And Alice readies up in the lobby
    Then nobody has started
    And Alice is told the match did not start

  Scenario: The link drops while the start is on its way
    Given Bob joins the lobby as "SILENT"
    And Bob readies up in the lobby
    And the lobby messages arrive
    When Alice readies up in the lobby
    And the link is cut
    Then Bob has not started

  Scenario: A build from before lobby picking is refused
    When a protocol 2 build joins
    Then Alice is told the match did not start
    And nobody has started
