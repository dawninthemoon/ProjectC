# Configure downloads by release URL and verify SHA-256 before extraction.
include(FetchContent)
if(POLICY CMP0135)
    cmake_policy(SET CMP0135 NEW)
endif()
FetchContent_Declare(BoostHeaders
    URL https://archives.boost.io/release/1.86.0/source/boost_1_86_0.tar.gz
    URL_HASH SHA256=2575e74ffc3ef1cd0babac2c1ee8bdb5782a0ee672b1912da40e5b4b591ca01f
    SOURCE_SUBDIR ProjectCHeaderOnly)
# SOURCE_SUBDIR intentionally has no CMakeLists: use only the release header tree.
FetchContent_MakeAvailable(BoostHeaders)
FetchContent_Declare(Json
    URL https://github.com/nlohmann/json/releases/download/v3.11.3/json.tar.xz
    URL_HASH SHA256=d6c65aca6b1ed68e7a182f4757257b107ae403032760ed6ef121c9d55e81757d)
FetchContent_MakeAvailable(Json)
find_package(Threads REQUIRED)
find_package(CURL REQUIRED)
add_library(ProjectCNetwork Network/WebsiteApi.cpp Network/Protocol.cpp Network/CardCatalog.cpp Network/YakouPrototype.cpp Network/YakouMatch.cpp Network/YakouChain.cpp Network/YakouReplay.cpp Network/YakouCommandGateway.cpp Network/YakouSession.cpp Network/YakouTransportHub.cpp Network/MatchSession.cpp Network/MatchManager.cpp Network/WebSocketServer.cpp)
target_include_directories(ProjectCNetwork PUBLIC Network)
target_compile_definitions(ProjectCNetwork PRIVATE PROJECTC_DATA_DIR="${CMAKE_CURRENT_SOURCE_DIR}/Data")
target_include_directories(ProjectCNetwork SYSTEM PRIVATE ${boostheaders_SOURCE_DIR})
target_compile_definitions(ProjectCNetwork PRIVATE BOOST_ALL_NO_LIB BOOST_ERROR_CODE_HEADER_ONLY)
target_link_libraries(ProjectCNetwork PUBLIC ProjectCGameCore nlohmann_json::nlohmann_json PRIVATE Threads::Threads CURL::libcurl)
if(WIN32)
    target_link_libraries(ProjectCNetwork PRIVATE ws2_32 mswsock bcrypt)
    target_compile_definitions(ProjectCNetwork PRIVATE _WIN32_WINNT=0x0A00)
endif()
add_executable(ProjectCNetworkServer Network/main.cpp)
target_link_libraries(ProjectCNetworkServer PRIVATE ProjectCNetwork)
add_custom_command(TARGET ProjectCNetworkServer POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_directory ${CMAKE_CURRENT_SOURCE_DIR}/Data $<TARGET_FILE_DIR:ProjectCNetworkServer>/Data)
add_custom_command(TARGET ProjectCNetworkServer POST_BUILD
    COMMAND ${CMAKE_COMMAND} -E copy_directory ${CMAKE_CURRENT_SOURCE_DIR}/Tests/LegacyData $<TARGET_FILE_DIR:ProjectCNetworkServer>/TestData)
add_executable(ProjectCNetworkTests Tests/NetworkTests.cpp Tests/RankedSessionTests.cpp Tests/HyakkiComboTests.cpp Tests/MulliganTests.cpp Tests/NewFactionTests.cpp)
target_link_libraries(ProjectCNetworkTests PRIVATE ProjectCNetwork)
add_test(NAME NetworkTests COMMAND ProjectCNetworkTests)
add_executable(ProjectCCardDataTests Tests/CardDataTests.cpp)
target_link_libraries(ProjectCCardDataTests PRIVATE ProjectCNetwork)
add_test(NAME CardDataTests COMMAND ProjectCCardDataTests)
add_executable(ProjectCYakouPrototypeTests Tests/YakouPrototypeTests.cpp)
target_link_libraries(ProjectCYakouPrototypeTests PRIVATE ProjectCNetwork)
add_test(NAME YakouPrototypeTests COMMAND ProjectCYakouPrototypeTests)
add_executable(ProjectCYakouMatchTests Tests/YakouMatchTests.cpp)
target_link_libraries(ProjectCYakouMatchTests PRIVATE ProjectCNetwork)
add_test(NAME YakouMatchTests COMMAND ProjectCYakouMatchTests)
add_executable(ProjectCAlpha02CardTests Tests/Alpha02CardTests.cpp)
target_link_libraries(ProjectCAlpha02CardTests PRIVATE ProjectCNetwork)
add_test(NAME Alpha02CardTests COMMAND ProjectCAlpha02CardTests)
add_executable(ProjectCYakouCommandGatewayTests Tests/YakouCommandGatewayTests.cpp)
target_link_libraries(ProjectCYakouCommandGatewayTests PRIVATE ProjectCNetwork)
add_test(NAME YakouCommandGatewayTests COMMAND ProjectCYakouCommandGatewayTests)
add_executable(ProjectCYakouSessionTests Tests/YakouSessionTests.cpp)
target_link_libraries(ProjectCYakouSessionTests PRIVATE ProjectCNetwork)
add_test(NAME YakouSessionTests COMMAND ProjectCYakouSessionTests)
add_executable(ProjectCYakouChainTests Tests/YakouChainTests.cpp)
target_link_libraries(ProjectCYakouChainTests PRIVATE ProjectCNetwork)
add_test(NAME YakouChainTests COMMAND ProjectCYakouChainTests)
find_package(Python3 REQUIRED COMPONENTS Interpreter)
add_test(NAME YakouClientDataSyncCheck COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/../Tools/SyncYakouClientData.py --check)
add_test(NAME Alpha02ClientDataSyncCheck COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/../Tools/SyncYakouClientData.py --alpha02 --check)
add_test(NAME CardDataExportCheck COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/../Tools/ExportCardData.py --check)
add_test(NAME WebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/WebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
add_test(NAME ContentWebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/ContentWebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
add_test(NAME YakouWebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/YakouWebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(YakouWebSocketIntegration PROPERTIES TIMEOUT 90)
add_test(NAME Alpha02WebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/Alpha02WebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(Alpha02WebSocketIntegration PROPERTIES TIMEOUT 180)
set_tests_properties(NetworkTests WebSocketIntegration ContentWebSocketIntegration PROPERTIES TIMEOUT 45)

add_test(NAME PersonalDeckWebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/PersonalDeckWebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(PersonalDeckWebSocketIntegration PROPERTIES TIMEOUT 45)
add_test(NAME MulliganWebSocketIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/MulliganWebSocketIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(MulliganWebSocketIntegration PROPERTIES TIMEOUT 45)

add_test(NAME CardDataValidationTests COMMAND ${Python3_EXECUTABLE} -m unittest discover
    -s ${CMAKE_CURRENT_SOURCE_DIR}/../Tools/Tests -p TestExportCardData.py -v)

add_test(NAME WebsiteBattleIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/WebsiteBattleIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(WebsiteBattleIntegration PROPERTIES TIMEOUT 120)

add_test(NAME OutboxRecoveryIntegration COMMAND ${Python3_EXECUTABLE}
    ${CMAKE_CURRENT_SOURCE_DIR}/Tests/OutboxRecoveryIntegration.py $<TARGET_FILE:ProjectCNetworkServer>)
set_tests_properties(OutboxRecoveryIntegration PROPERTIES TIMEOUT 90)

add_library(ProjectCYakouAi STATIC AI/YakouAi.cpp AI/YakouUtility.cpp AI/YakouForward.cpp AI/YakouBeam.cpp AI/YakouHeadless.cpp)
target_include_directories(ProjectCYakouAi PUBLIC AI)
target_link_libraries(ProjectCYakouAi PUBLIC ProjectCNetwork)
add_executable(ProjectCYakouHeadless AI/main.cpp)
target_link_libraries(ProjectCYakouHeadless PRIVATE ProjectCYakouAi)
add_executable(ProjectCYakouAiTests Tests/YakouAiTests.cpp)
target_link_libraries(ProjectCYakouAiTests PRIVATE ProjectCYakouAi)
add_test(NAME YakouAiTests COMMAND ProjectCYakouAiTests)
