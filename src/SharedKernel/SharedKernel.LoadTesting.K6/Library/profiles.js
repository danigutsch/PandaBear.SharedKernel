const defaultVariables = Object.freeze({
  profile: 'SK_K6_PROFILE',
  vus: 'SK_K6_VUS',
  duration: 'SK_K6_DURATION',
});

/**
 * Validates and freezes the profiles of a scenario. A profile has a scenarioName, an executor, vus, a duration, a gracefulStop,
 * and thresholds; the key is the name that a run selects it by.
 */
export function defineProfiles(definitions) {
  const names = Object.keys(definitions);

  if (names.length === 0) {
    throw new Error('At least one profile is required.');
  }

  for (const name of names) {
    const profile = definitions[name];

    for (const field of ['scenarioName', 'executor', 'vus', 'duration', 'thresholds']) {
      if (profile[field] === undefined) {
        throw new Error(`Profile '${name}' needs ${field}.`);
      }
    }

    Object.freeze(profile.thresholds);
    Object.freeze(profile);
  }

  return Object.freeze(Object.assign({}, definitions));
}

/** Returns the name of the selected profile: the profile variable, trimmed and lower-cased, or 'smoke'. */
export function selectedProfileName(variables = defaultVariables) {
  return (__ENV[variables.profile] || 'smoke').trim().toLowerCase();
}

/**
 * Returns the selected profile with the vus and duration overrides applied. The profile, vus, and duration variables default to
 * SK_K6_PROFILE, SK_K6_VUS, and SK_K6_DURATION; a scenario that names its own variables in its configuration file passes them.
 * An unknown profile name, or a vus override that is not a positive whole number, throws.
 */
export function selectProfile(profiles, variables = defaultVariables) {
  const name = selectedProfileName(variables);

  if (!Object.hasOwn(profiles, name)) {
    throw new Error(`Unsupported ${variables.profile} '${name}'. Supported profiles: ${Object.keys(profiles).join(', ')}.`);
  }

  const profile = profiles[name];
  const rawVus = (__ENV[variables.vus] || '').trim();
  const vus = rawVus === '' ? profile.vus : Number(rawVus);

  if (!Number.isInteger(vus) || vus < 1) {
    throw new Error(`${variables.vus} must be a positive whole number.`);
  }

  const duration = (__ENV[variables.duration] || '').trim();

  return Object.assign({ name }, profile, { vus, duration: duration || profile.duration });
}

/** Builds the k6 options of a selected profile: its thresholds and one scenario carrying the tags and the profile name. */
export function createProfileOptions(profile, tags = {}) {
  const scenario = {
    executor: profile.executor,
    vus: profile.vus,
    duration: profile.duration,
    tags: Object.assign({}, tags, { profile: profile.name }),
  };

  if (profile.gracefulStop !== undefined) {
    scenario.gracefulStop = profile.gracefulStop;
  }

  return {
    thresholds: profile.thresholds,
    scenarios: { [profile.scenarioName]: scenario },
  };
}
