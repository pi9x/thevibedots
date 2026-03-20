use serde::Deserialize;

#[derive(Deserialize, Clone, Debug)]
pub struct Config {
    #[serde(default = "default_eventstore_url")]
    pub eventstore_url: String,

    #[serde(default = "default_redis_url")]
    pub redis_url: String,

    #[serde(default = "default_port")]
    pub port: u16,
}

fn default_eventstore_url() -> String { "esdb://localhost:2113?tls=false".into() }
fn default_redis_url()      -> String { "redis://localhost:6379".into() }
fn default_port()           -> u16    { 8081 }

impl Config {
    pub fn from_env() -> anyhow::Result<Self> {
        envy::from_env().map_err(Into::into)
    }
}
