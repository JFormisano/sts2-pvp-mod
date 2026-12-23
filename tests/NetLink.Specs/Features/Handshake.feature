Feature: Connecting two players
  Two players join the same match. The host decides the seed, and both must run the same game and mod version.

  Scenario: Both players get the same seed and start together
    Given a host and a client with matching versions and seed "ROUND-1"
    When the client connects
    Then both players are connected to the same match
    And the client's seed is "ROUND-1"
    When both players ready up
    Then the match starts for both players

  Scenario: The match waits for the slower player to ready up
    Given a host and a client with matching versions and seed "ROUND-1"
    When the client connects
    And only the host readies up
    Then the match has not started

  Scenario Outline: Mismatched versions are refused
    Given a host on game "<hostGame>" mod "<hostMod>" and a client on game "<clientGame>" mod "<clientMod>"
    When the client connects
    Then the client is refused with a reason mentioning "<reason>"
    And both players are disconnected

    Examples:
      | hostGame | hostMod | clientGame | clientMod | reason       |
      | 1.0      | 0.1     | 1.1        | 0.1       | game versions |
      | 1.0      | 0.1     | 1.0        | 0.2       | mod builds   |

  Scenario: A build from before the "watched" message is refused
    Given a host waiting on game "1.0" mod "0.1"
    When a guest on protocol 4 with the same versions says hello
    Then the guest is told the mod builds don't match
    And the host has disconnected
