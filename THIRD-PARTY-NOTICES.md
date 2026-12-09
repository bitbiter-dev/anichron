# Third-party notices

Anichron is licensed under the AGPL-3.0. It ships the following third-party data, whose licence requires
attribution.

## Time zone boundaries

The Worker looks up the time zone at a photo's position offline with
[GeoTimeZone](https://github.com/mattjohnsonpint/GeoTimeZone) (MIT), whose boundary data is derived from
[timezone-boundary-builder](https://github.com/evansiroky/timezone-boundary-builder).

> Time zone boundary data © timezone-boundary-builder contributors, made available under the
> [Open Database License (ODbL) v1.0](https://opendatacommons.org/licenses/odbl/1-0/). The boundaries
> are derived from © OpenStreetMap contributors, also under the ODbL.

## Passphrase word list

The API builds temporary passwords from the
[EFF large wordlist](https://www.eff.org/dice) (`src/Anichron.API/Security/PassphraseWords.txt`), with its dice
numbers and its four hyphenated words removed.

> Word list © Electronic Frontier Foundation, made available under the
> [Creative Commons Attribution 3.0 United States License (CC BY 3.0 US)](https://creativecommons.org/licenses/by/3.0/us/).
