drop table if exists game_sessions;
drop table if exists players;
drop table if exists history_daily_mode;

create table if not exists players (
    id serial primary key,
    player_uid uuid unique not null,
    preferences json,
    last_connection timestamp default current_timestamp,
    created_at timestamp not null default current_timestamp
);

create table if not exists game_sessions (
    id serial primary key,
    game_uid uuid unique not null,
    player_id integer not null references players(id),
    answer_monster_id integer not null references monsters(id),
    state text not null default 'Ongoing',
    game_mode integer not null,
    game_data json not null default json('[]'),
    start_time timestamp not null default current_timestamp,
    last_update timestamp not null,
    end_time timestamp,
    
    constraint game_sessions_state_check_coherent_value check (state in ('Ongoing', 'Expired', 'Win'))
);

create index game_sessions_player_mode_start on game_sessions(player_id, game_mode, start_time);
create unique index unique_game_sessions_one_daily_per_player_per_day on game_sessions(player_id, game_mode, (start_time::date))
    where game_mode = 1; -- GameModes.Daily = 1
create index game_sessions_daily_start on game_sessions(start_time) where game_mode = 1;

create table if not exists history_daily_mode (
    id serial primary key,
    date date unique not null,
    answer_monster_id integer not null references monsters(id)
);