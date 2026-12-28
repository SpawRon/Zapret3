-- The trusted worker prepends an exact map of built-in domain suffixes to numeric IDs.
-- Only a tuple of three integers is emitted. Never emit addresses, names or payloads.
local function emit(kind, group, item)
    DLOG_ERR("Z3|" .. kind .. "|" .. group .. "|" .. item)
end

local function group_for(host)
    if type(host) ~= "string" then return -1 end
    host = host:lower()
    while host do
        if z3_groups[host] then return z3_groups[host] end
        host = host:match("^[^.]+%.(.+)$")
    end
    return -1
end

-- Keep the shipped decision algorithm intact. Inspect records that the stock
-- detector updates once for each connection, not raw packets or DNS responses.
function z3_circular(ctx, desync)
    local host = desync.track and automate_host_record(desync)
    if not host then return circular(ctx, desync) end
    local conn = automate_conn_record(desync)
    local prior = host.nstrategy or 1
    if not host.z3_group then host.z3_group = group_for(desync.track.hostname) end
    local id = host.z3_group
    local checked = conn.nocheck
    if not conn.z3_seen and desync.outgoing and desync.l7payload == "tls_client_hello" then
        conn.z3_seen = true
        emit(3,id,prior)
    end
    local verdict = circular(ctx, desync)
    if not checked and conn.nocheck then emit(conn.failure and 1 or 0,id,prior) end
    if host.nstrategy and host.nstrategy ~= prior then emit(2,id,host.nstrategy) end
    return verdict
end

-- Browser calls may use STUN. Count an actual Binding Success only after a Binding
-- Request on this flow with the same 96-bit transaction ID. That value stays in
-- memory on the flow only and is never part of a message to the desktop.
function z3_voice(ctx, desync)
    local track = desync.track
    if not track or not track.lua_state then return end
    local state = track.lua_state
    local p = desync.dis and desync.dis.payload
    if type(p) ~= "string" or #p < 20 then return end
    if desync.l7payload == "discord_ip_discovery" and desync.outgoing then
        if not state.z3_d then state.z3_d=true;emit(6,-1,0) end
        return
    end
    if p:sub(5,8) ~= string.char(33,18,164,66) then return end
    local key = p:sub(9,20)
    if desync.outgoing and p:byte(1)==0 and p:byte(2)==1 then
        if not state.z3_tx then state.z3_tx={} end
        if not state.z3_tx[key] and (state.z3_count or 0)<3 then
            state.z3_count=(state.z3_count or 0)+1
            state.z3_tx[key]=true
            emit(4,-1,0)
        end
    elseif not desync.outgoing and p:byte(1)==1 and p:byte(2)==1 and state.z3_tx and state.z3_tx[key] then
        state.z3_tx[key]=nil
        emit(5,-1,0)
    end
end
